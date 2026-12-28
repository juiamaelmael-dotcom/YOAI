using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;

namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class ModelManager : IModelManager
{
    private readonly IInstalledModelRepository _models;
    private readonly ILicenseRepository _licenses;
    private readonly IDeviceCapabilityManager _device;
    private readonly IDbConnectionFactory _database;
    private readonly ModelStorageOptions _storage;

    public ModelManager(
        IInstalledModelRepository models,
        ILicenseRepository licenses,
        IDeviceCapabilityManager device,
        IDbConnectionFactory database,
        ModelStorageOptions storage)
    {
        _models = models;
        _licenses = licenses;
        _device = device;
        _database = database;
        _storage = storage;
    }

    private string ModelsDirectory => Path.Combine(_storage.RootDirectory, "models");

    private string FullPath(InstalledModel model) =>
        Path.GetFullPath(Path.Combine(_storage.RootDirectory, model.RelativePath));

    public async Task<IReadOnlyList<ManagedModel>> ListAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _models.ListAsync(cancellationToken);
        if (await EnsureDefaultAsync(rows, cancellationToken))
        {
            rows = await _models.ListAsync(cancellationToken);
        }

        var licenses = (await _licenses.ListAsync(cancellationToken)).ToDictionary(license => license.Id);
        return rows.Select(row => Describe(row, licenses.GetValueOrDefault(row.LicenseId))).ToList();
    }

    public async Task<ManagedModel?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken)).FirstOrDefault(model => model.Model.Id == id);

    public async Task<ManagedModel?> GetDefaultAsync(CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken)).FirstOrDefault(model => model.Model.IsDefault);

    public Task<bool> SetDefaultAsync(string id, CancellationToken cancellationToken = default) =>
        _models.SetDefaultAsync(id, cancellationToken);

    public async Task<LoadDecision> CheckBeforeLoadAsync(string id, CancellationToken cancellationToken = default)
    {
        var managed = await GetAsync(id, cancellationToken);
        if (managed is null)
        {
            return new LoadDecision(false, ["That model is not installed."], []);
        }

        var report = await _device.EvaluateAsync();
        return ModelLoadGate.Evaluate(managed, report, managed.Model.ModelType);
    }

    public async Task<IntegrityResult> VerifyIntegrityAsync(
        string id,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var managed = await GetAsync(id, cancellationToken);
        if (managed is null || managed.FileState == ModelFileState.Missing)
        {
            return new IntegrityResult(IntegrityOutcome.FileMissing, managed?.Model.Sha256, null);
        }

        var expected = managed.Model.Sha256;
        if (string.IsNullOrEmpty(expected))
        {
            return new IntegrityResult(IntegrityOutcome.NoChecksumRecorded, null, null);
        }

        var actual = await Sha256Verifier.ComputeHexAsync(FullPath(managed.Model), progress, cancellationToken);
        if (Sha256Verifier.Matches(expected, actual))
        {
            if (managed.Model.Status != DBValues.ModelStatus.Installed && managed.FileState == ModelFileState.Present)
            {
                await _models.UpdateStatusAsync(id, DBValues.ModelStatus.Installed, managed.Model.SizeBytes, cancellationToken);
            }

            return new IntegrityResult(IntegrityOutcome.Verified, expected, actual);
        }

        await _models.UpdateStatusAsync(id, DBValues.ModelStatus.Failed, managed.BytesOnDisk, cancellationToken);
        return new IntegrityResult(IntegrityOutcome.Mismatch, expected, actual);
    }

    public async Task RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        var model = await _models.GetByIdAsync(id, cancellationToken);
        if (model is null)
        {
            return;
        }

        var path = FullPath(model);
        DeleteIfExists(path);
        DeleteIfExists(path + ".partial");
        await _models.DeleteAsync(id, cancellationToken);
    }

    public async Task<StorageSummary> GetStorageSummaryAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _models.ListAsync(cancellationToken);
        long modelBytes = 0;
        long partialBytes = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = FullPath(row);
            modelBytes += LengthOrZero(path);
            partialBytes += LengthOrZero(path + ".partial");
        }

        var databasePath = _database.DatabasePath;
        var databaseBytes = LengthOrZero(databasePath) + LengthOrZero(databasePath + "-wal") + LengthOrZero(databasePath + "-shm");
        var report = await _device.EvaluateAsync();
        return new StorageSummary(
            modelBytes,
            partialBytes,
            databaseBytes,
            report.Info.AvailableStorageBytes,
            report.Info.TotalStorageBytes);
    }

    public async Task<IReadOnlyList<OrphanFile>> FindOrphansAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(ModelsDirectory))
        {
            return [];
        }

        var rows = await _models.ListAsync(cancellationToken);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = FullPath(row);
            known.Add(path);
            if (row.Status != DBValues.ModelStatus.Installed)
            {
                known.Add(path + ".partial");
            }
        }

        return Directory.EnumerateFiles(ModelsDirectory)
            .Select(Path.GetFullPath)
            .Where(file => !known.Contains(file))
            .Select(file => new OrphanFile(file, LengthOrZero(file)))
            .ToList();
    }

    public async Task<long> DeleteOrphansAsync(CancellationToken cancellationToken = default)
    {
        long freed = 0;
        foreach (var orphan in await FindOrphansAsync(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Delete(orphan.FilePath);
                freed += orphan.SizeBytes;
            }
            catch (IOException)
            {
                // A file in use is left for a later cleanup attempt.
            }
            catch (UnauthorizedAccessException)
            {
                // A file that cannot be accessed is left for a later cleanup attempt.
            }
        }

        return freed;
    }

    private async Task<bool> EnsureDefaultAsync(IReadOnlyList<InstalledModel> rows, CancellationToken cancellationToken)
    {
        var changed = false;
        foreach (var type in new[] { DBValues.ModelType.Chat, DBValues.ModelType.Embedding })
        {
            var candidates = rows
                .Where(model => model.ModelType == type && model.Status == DBValues.ModelStatus.Installed)
                .OrderBy(model => model.CreatedAt)
                .ToList();
            if (candidates.Count == 0 || candidates.Any(model => model.IsDefault))
            {
                continue;
            }

            changed |= await _models.SetDefaultAsync(candidates[0].Id, cancellationToken);
        }

        return changed;
    }

    private ManagedModel Describe(InstalledModel row, License? license)
    {
        var path = FullPath(row);
        var length = LengthOrZero(path);
        var state = !File.Exists(path)
            ? ModelFileState.Missing
            : length != row.SizeBytes ? ModelFileState.WrongSize : ModelFileState.Present;
        return new ManagedModel(row, license, state, length, LengthOrZero(path + ".partial"));
    }

    private static long LengthOrZero(string path) => File.Exists(path) ? new FileInfo(path).Length : 0L;

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
