using System.Buffers.Binary;
using System.Security.Cryptography;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using DbValues = OfflineAIAssistant.Models.DBValues;

namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class ModelInstaller : IModelInstaller
{
    private readonly IInstalledModelRepository _models;
    private readonly ILicenseRepository _licenses;
    private readonly IModelDownloader _downloader;
    private readonly IDeviceInfoProvider _device;
    private readonly ModelStorageOptions _storage;

    public ModelInstaller(
        IInstalledModelRepository models,
        ILicenseRepository licenses,
        IModelDownloader downloader,
        IDeviceInfoProvider device,
        ModelStorageOptions storage)
    {
        _models = models;
        _licenses = licenses;
        _downloader = downloader;
        _device = device;
        _storage = storage;
    }

    public Task<InstalledModel> InstallAsync(
        ModelCatalogEntry entry,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        RunInstallAsync(
            entry,
            progress,
            reuseExistingBytes: true,
            (finalPath, token) => _downloader.DownloadAsync(
                new Uri(entry.DownloadUrl),
                finalPath,
                entry.SizeBytes,
                new InlineProgress<DownloadProgress>(p =>
                    progress?.Report(new InstallProgress(InstallStage.Downloading, p.BytesDownloaded, p.TotalBytes))),
                token),
            cancellationToken);

    public Task<InstalledModel> ImportAsync(
        ModelCatalogEntry entry,
        Stream source,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        RunInstallAsync(
            entry,
            progress,
            reuseExistingBytes: false,
            (finalPath, token) => CopyIntoPlaceAsync(source, entry, finalPath, progress, token),
            cancellationToken);

    public async Task<InstalledModel> ImportCustomChatAsync(
        string fileName,
        Stream source,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(source);
        if (!string.Equals(Path.GetExtension(fileName), ".gguf", StringComparison.OrdinalIgnoreCase) ||
            fileName.IndexOfAny(['/', '\\']) >= 0 ||
            !source.CanRead)
        {
            throw new ModelImportException("Choose a readable .gguf model file.");
        }

        progress?.Report(new InstallProgress(InstallStage.CheckingStorage, 0, 0));
        var device = await _device.GetSnapshotAsync();
        var available = device.AvailableStorageBytes;
        if (available is not null && available <= ModelFitChecker.StorageSafetyMarginBytes)
        {
            throw new InsufficientStorageException(ModelFitChecker.StorageSafetyMarginBytes + 1, available.Value);
        }

        var directory = Path.Combine(_storage.RootDirectory, "models");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $"{Guid.NewGuid():N}.importing");
        string? finalPath = null;
        var finalFileCreated = false;
        var modelRecorded = false;

        try
        {
            long size = 0;
            byte[] header = new byte[8];
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1024 * 1024];
            await using (var target = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, useAsync: true))
            {
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var previousSize = size;
                    size = checked(size + read);
                    if (available is long free && size > free - ModelFitChecker.StorageSafetyMarginBytes)
                    {
                        throw new InsufficientStorageException(size + ModelFitChecker.StorageSafetyMarginBytes, free);
                    }

                    var headerCount = (int)Math.Min(Math.Max(0, header.Length - previousSize), read);
                    if (headerCount > 0)
                    {
                        buffer.AsSpan(0, headerCount).CopyTo(header.AsSpan((int)previousSize, headerCount));
                    }

                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    progress?.Report(new InstallProgress(InstallStage.Downloading, size, source.CanSeek ? source.Length : 0));
                }

                await target.FlushAsync(cancellationToken);
            }

            var version = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
            if (size < header.Length || !header.AsSpan(0, 4).SequenceEqual("GGUF"u8) || version is < 1 or > 3)
            {
                throw new ModelImportException("This file does not have a supported GGUF model header. Choose a compatible chat model in GGUF format.");
            }

            var checksum = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            var id = $"custom-{checksum}";
            var existing = await _models.GetByIdAsync(id, cancellationToken);
            if (existing is not null)
            {
                var existingPath = Path.Combine(_storage.RootDirectory, existing.RelativePath);
                if (existing.Status == DbValues.ModelStatus.Installed && File.Exists(existingPath))
                {
                    return existing;
                }

                throw new ModelImportException("This model is already recorded but is not ready. Remove its existing entry, then import it again.");
            }

            var safeBaseName = Path.GetFileNameWithoutExtension(fileName).Trim();
            if (string.IsNullOrWhiteSpace(safeBaseName))
            {
                safeBaseName = "Imported chat model";
            }

            var storedFileName = $"{id}.gguf";
            finalPath = Path.Combine(directory, storedFileName);
            var relativePath = $"models/{storedFileName}";
            var licenseId = "user-provided-unverified";
            if (await _licenses.GetByIdAsync(licenseId, cancellationToken) is null)
            {
                await _licenses.AddAsync(
                    new License(
                        Id: licenseId,
                        Name: "User-provided (unverified)",
                        SpdxId: "NOASSERTION",
                        LicenseUrl: null,
                        CommercialUse: DbValues.CommercialUse.Unverified,
                        AttributionRequired: true,
                        TermsSummary: "The model's source and license were not verified by YOAI. Check the creator's license and terms before use or redistribution.",
                        VerifiedAt: null,
                        CreatedAt: DbTime.Now()),
                    cancellationToken);
            }

            File.Move(temporaryPath, finalPath);
            finalFileCreated = true;
            var model = new InstalledModel(
                Id: id,
                LicenseId: licenseId,
                Name: id,
                DisplayName: safeBaseName,
                ModelType: DbValues.ModelType.Chat,
                Format: DbValues.ModelFormat.Gguf,
                Quantization: "User-provided",
                ParameterCount: null,
                ContextLength: null,
                FileName: storedFileName,
                RelativePath: relativePath,
                SizeBytes: size,
                DownloadedBytes: size,
                Sha256: checksum,
                SourceUrl: null,
                Status: DbValues.ModelStatus.Installed,
                IsDefault: false,
                InstalledAt: DbTime.Now(),
                LastUsedAt: null,
                CreatedAt: DbTime.Now());

            await _models.AddAsync(model, cancellationToken);
            modelRecorded = true;
            progress?.Report(new InstallProgress(InstallStage.Finishing, size, size));
            return model;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InsufficientStorageException)
        {
            throw;
        }
        catch (ModelImportException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ModelImportException("Could not copy this model. Check the file and available phone storage, then try again.", ex);
        }
        finally
        {
            DeleteQuietly(temporaryPath);
            if (!modelRecorded && finalFileCreated && finalPath is not null)
            {
                DeleteQuietly(finalPath);
            }
        }
    }

    private async Task<InstalledModel> RunInstallAsync(
        ModelCatalogEntry entry,
        IProgress<InstallProgress>? progress,
        bool reuseExistingBytes,
        Func<string, CancellationToken, Task> acquireAsync,
        CancellationToken cancellationToken)
    {
        var relativePath = $"models/{entry.FileName}";
        var finalPath = Path.Combine(_storage.RootDirectory, "models", entry.FileName);
        var partialPath = finalPath + ".partial";

        var existing = await _models.GetByIdAsync(entry.Id, cancellationToken);
        if (existing is { Status: DbValues.ModelStatus.Installed } && LengthOrZero(finalPath) == entry.SizeBytes)
        {
            return existing;
        }

        progress?.Report(new InstallProgress(InstallStage.CheckingStorage, 0, entry.SizeBytes));
        var alreadyOnDisk = reuseExistingBytes ? Math.Max(LengthOrZero(partialPath), LengthOrZero(finalPath)) : 0;
        var snapshot = await _device.GetSnapshotAsync();
        var fit = ModelFitChecker.Evaluate(entry, snapshot, alreadyOnDisk);
        if (!fit.HasEnoughStorage)
        {
            throw new InsufficientStorageException(fit.RequiredStorageBytes, fit.AvailableStorageBytes ?? 0);
        }

        var licenseId = entry.LicenseName.ToLowerInvariant();
        if (await _licenses.GetByIdAsync(licenseId, cancellationToken) is null)
        {
            await _licenses.AddAsync(
                new License(
                    Id: licenseId,
                    Name: entry.LicenseName,
                    SpdxId: entry.LicenseName,
                    LicenseUrl: entry.LicenseUrl,
                    CommercialUse: DbValues.CommercialUse.Allowed,
                    AttributionRequired: true,
                    TermsSummary: "As shown on the model's Hugging Face page. Keep the license text and notices when redistributing. Full text not yet reviewed.",
                    VerifiedAt: null,
                    CreatedAt: DbTime.Now()),
                cancellationToken);
        }

        if (existing is null)
        {
            await _models.AddAsync(
                new InstalledModel(
                    Id: entry.Id,
                    LicenseId: licenseId,
                    Name: entry.Id,
                    DisplayName: entry.DisplayName,
                    ModelType: entry.ModelType,
                    Format: DbValues.ModelFormat.Gguf,
                    Quantization: entry.Quantization,
                    ParameterCount: null,
                    ContextLength: null,
                    FileName: entry.FileName,
                    RelativePath: relativePath,
                    SizeBytes: entry.SizeBytes,
                    DownloadedBytes: alreadyOnDisk,
                    Sha256: null,
                    SourceUrl: entry.DownloadUrl,
                    Status: DbValues.ModelStatus.Downloading,
                    IsDefault: false,
                    InstalledAt: null,
                    LastUsedAt: null,
                    CreatedAt: DbTime.Now()),
                cancellationToken);
        }
        else
        {
            await _models.UpdateStatusAsync(entry.Id, DbValues.ModelStatus.Downloading, alreadyOnDisk, cancellationToken);
        }

        try
        {
            await acquireAsync(finalPath, cancellationToken);
            await _models.UpdateStatusAsync(entry.Id, DbValues.ModelStatus.Verifying, entry.SizeBytes, cancellationToken);

            var actualHash = await Sha256Verifier.ComputeHexAsync(
                finalPath,
                new InlineProgress<double>(fraction =>
                    progress?.Report(new InstallProgress(InstallStage.Verifying, (long)(fraction * entry.SizeBytes), entry.SizeBytes))),
                cancellationToken);

            if (!Sha256Verifier.Matches(entry.Sha256, actualHash))
            {
                DeleteQuietly(finalPath);
                await _models.UpdateStatusAsync(entry.Id, DbValues.ModelStatus.Failed, 0, CancellationToken.None);
                throw new ModelIntegrityException(entry.Sha256, actualHash);
            }

            progress?.Report(new InstallProgress(InstallStage.Finishing, entry.SizeBytes, entry.SizeBytes));
            await _models.SetChecksumAsync(entry.Id, actualHash.ToLowerInvariant(), cancellationToken);
            await _models.UpdateStatusAsync(entry.Id, DbValues.ModelStatus.Installed, entry.SizeBytes, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ModelIntegrityException)
        {
            throw;
        }
        catch (Exception)
        {
            await TryMarkFailedAsync(entry.Id, LengthOrZero(partialPath));
            throw;
        }

        return (await _models.GetByIdAsync(entry.Id, cancellationToken))!;
    }

    private static async Task CopyIntoPlaceAsync(
        Stream source,
        ModelCatalogEntry entry,
        string finalPath,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (source.CanSeek && source.Length != entry.SizeBytes)
        {
            throw new ModelImportException(WrongSizeMessage(entry, source.Length));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        var partialPath = finalPath + ".partial";
        long copied = 0;
        var tooLarge = false;

        try
        {
            await using (var target = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
            {
                var buffer = new byte[1024 * 1024];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
                {
                    copied += read;
                    if (copied > entry.SizeBytes)
                    {
                        tooLarge = true;
                        break;
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    progress?.Report(new InstallProgress(InstallStage.Downloading, copied, entry.SizeBytes));
                }

                await target.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            DeleteQuietly(partialPath);
            throw;
        }
        catch (IOException ex)
        {
            DeleteQuietly(partialPath);
            throw new ModelImportException("Could not copy the file. Check that it is readable and that the phone has enough free storage.", ex);
        }

        if (tooLarge || copied != entry.SizeBytes)
        {
            DeleteQuietly(partialPath);
            throw new ModelImportException(WrongSizeMessage(entry, copied));
        }

        File.Move(partialPath, finalPath, overwrite: true);
        progress?.Report(new InstallProgress(InstallStage.Downloading, entry.SizeBytes, entry.SizeBytes));
    }

    private static string WrongSizeMessage(ModelCatalogEntry entry, long actualBytes) =>
        $"This file is {OfflineAIAssistant.Helpers.ByteSizeFormatter.Format(actualBytes)}, but {entry.FileName} should be " +
        $"{OfflineAIAssistant.Helpers.ByteSizeFormatter.Format(entry.SizeBytes)}. It may be the wrong file or a different version.";

    private async Task TryMarkFailedAsync(string id, long downloadedBytes)
    {
        try
        {
            await _models.UpdateStatusAsync(id, DbValues.ModelStatus.Failed, downloadedBytes, CancellationToken.None);
        }
        catch (Exception)
        {
            // The original error matters more than a failure to record it.
        }
    }

    private static long LengthOrZero(string path) => File.Exists(path) ? new FileInfo(path).Length : 0L;

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
