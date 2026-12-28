# Phase 12 - Release guide (Offline AI Assistant)

Everything here is a procedure for you to run. Nothing in this guide has been run for you: **do not call the app release-ready until
every box in section 9 is checked on a real phone using the Release build.**

## 1. Decisions only you can make
| Decision | Why it matters |
|---|---|
| **Application ID** (for example `com.yourname.offlineai`) | The current value `com.companyname.offlineaiassistant` is the template placeholder. The ID can **never** be changed after you publish. Use lower case, letters and dots. |
| **Where to distribute** | Google Play needs the 16 KB fix (section 7) and an AAB. A direct APK (website, GitHub release, friends) has no 16 KB deadline. |
| **Developer name and contact email** | Needed for the privacy policy and the Play listing. |

## 2. Project file changes (`OfflineAIAssistant\OfflineAIAssistant.csproj`)
Make these edits in the first `<PropertyGroup>`:

```xml
<ApplicationTitle>Offline AI Assistant</ApplicationTitle>
<ApplicationId>com.yourname.offlineai</ApplicationId>              <!-- your choice, see section 1 -->
<ApplicationDisplayVersion>1.0.0</ApplicationDisplayVersion>
<ApplicationVersion>1</ApplicationVersion>                           <!-- +1 for every build you upload -->
<SupportedOSPlatformVersion>29.0</SupportedOSPlatformVersion>        <!-- was 21.0; the app requires Android 10 -->
<Platforms>AnyCPU</Platforms>                                        <!-- was AnyCPU;ARM32: the AI engine has no 32-bit ARM build -->
```

Add this group after it (Release builds only):

```xml
<PropertyGroup Condition="'$(Configuration)' == 'Release'">
  <AndroidLinkMode>SdkOnly</AndroidLinkMode>            <!-- trims only Microsoft/Mono code, never LLamaSharp, PdfPig or SQLite -->
  <RuntimeIdentifier>android-arm64</RuntimeIdentifier>   <!-- real phones only; smaller package. Use Debug for the emulator (x86_64). -->
  <AndroidPackageFormat>apk</AndroidPackageFormat>       <!-- use aab for Google Play, see section 5 -->
  <DebugSymbols>false</DebugSymbols>
</PropertyGroup>
```

Why `SdkOnly`: aggressive trimming can remove code that is only used through reflection or native calls. Do not enable full trimming or AOT for the
first release. If you want faster startup later, test them as a separate experiment.

## 3. Privacy settings in the Android project
1. Add the new file `Platforms\Android\Resources\xml\data_extraction_rules.xml` (it is in the zip).
2. Open `Platforms\Android\MainApplication.cs` and change the attribute to:
   ```csharp
   [Application(AllowBackup = false, DataExtractionRules = "@xml/data_extraction_rules")]
   ```
   If the compiler says `DataExtractionRules` does not exist, or your project uses `AndroidManifest.xml`, set `android:allowBackup="false"` and
   `android:dataExtractionRules="@xml/data_extraction_rules"` on the `<application>` element of `Platforms\Android\AndroidManifest.xml` instead.
3. Open `Platforms\Android\AndroidManifest.xml` and check the permissions. The app needs **only**:
   `android.permission.INTERNET` and `android.permission.ACCESS_NETWORK_STATE`.
   It uses the system file picker, so it needs **no** storage permission. Remove anything else (for example `READ_EXTERNAL_STORAGE`, `WRITE_EXTERNAL_STORAGE`,
   `CAMERA`, `RECORD_AUDIO`, location).
4. After a build, check the merged manifest: `OfflineAIAssistant\obj\Release\net10.0-android\android\AndroidManifest.xml`.

## 4. Icon, splash and legal screen
- Copy the files from the zip into `Resources\AppIcon\` (appicon.svg, appiconfg.svg) and `Resources\Splash\` (splash.svg), replacing the default ones.
- `Resources\Raw\THIRD_PARTY_NOTICES.txt` is shown by Settings > Privacy and licenses. Keep it in sync with the packages in the `.csproj` files.
- Add the route and registrations:
  - `Routes.cs`: `public const string Legal = "LegalPage";`
  - `AppShell.xaml.cs`: `Routing.RegisterRoute(Routes.Legal, typeof(LegalPage));`
  - `MauiProgram.cs`: `services.AddTransient<LegalViewModel>();` and `services.AddTransient<LegalPage>();`

## 5. Create your signing key (once) and build
Your signing key proves that updates come from you. **If you lose it you can never update the app under the same ID. If someone else gets it, they can publish
as you.** Keep two offline backups (for example an encrypted USB stick and a password manager attachment). Never put the key file or its passwords in the
project, in source control, or in a chat.

```powershell
# 1. Create the key once. Find keytool: 'where.exe keytool' or the Java SDK folder from
#    Visual Studio > Tools > Options > Xamarin > Android Settings.
keytool -genkeypair -v -keystore "D:\Secure\offlineai-release.keystore" -alias offlineai -keyalg RSA -keysize 2048 -validity 10000

# 2. Give the passwords to the build through environment variables (this PowerShell window only).
$env:OFFLINEAI_KS_PASS  = Read-Host "Keystore password"
$env:OFFLINEAI_KEY_PASS = Read-Host "Key password"

# 3. Build a signed APK (direct install / website):
cd "D:\My Code\OfflineAIAssistant"
dotnet publish OfflineAIAssistant\OfflineAIAssistant.csproj -f net10.0-android -c Release `
  -p:AndroidPackageFormat=apk -p:AndroidKeyStore=true `
  -p:AndroidSigningKeyStore="D:\Secure\offlineai-release.keystore" -p:AndroidSigningKeyAlias=offlineai `
  -p:AndroidSigningStorePass=env:OFFLINEAI_KS_PASS -p:AndroidSigningKeyPass=env:OFFLINEAI_KEY_PASS

# 4. Build a signed AAB (Google Play): same command with -p:AndroidPackageFormat=aab
```
The result is under `OfflineAIAssistant\bin\Release\net10.0-android\android-arm64\publish\`.
If MSBuild does not accept the `env:` form for the passwords in your SDK version, build with **Build > Publish** (Archive Manager) in Visual Studio instead,
which asks for the key interactively. Either way, never type the passwords into a file in the project.

## 6. Check the package before you trust it
```powershell
# Contents: the native AI libraries must be inside, for arm64 only
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::OpenRead("<path to your .apk>").Entries | Where-Object { $_.FullName -like "lib/*" } | Select FullName, Length

# Signature (apksigner is in the Android SDK, build-tools\<version>\)
& "<android-sdk>\build-tools\<version>\apksigner.bat" verify --print-certs "<path to your .apk>"

# Alignment of the zip itself (16 KB mode)
& "<android-sdk>\build-tools\<version>\zipalign.exe" -c -P 16 -v 4 "<path to your .apk>"
```
Expected: `lib/arm64-v8a/` contains libllama.so, libggml.so, libggml-base.so, libggml-cpu.so, libmtmd.so, libe_sqlite3.so (and the .NET runtime libraries);
the signature verifies with **your** certificate (not the Android debug one).

Install the release build over USB and run **all tests on this build** (a Release build behaves differently from Debug):
```powershell
adb install -r "<path to your .apk>"
```
(If a Debug build with a different signature is installed, uninstall it first. That deletes the app's data, including downloaded models.)

## 7. The 16 KB memory page problem (open)
- **Facts:** your build warns `XA0141` for `libllama.so`, `libggml.so`, `libggml-base.so`, `libggml-cpu.so` and `libmtmd.so` from `LLamaSharp.Backend.Cpu.Android 0.30.0`:
  they are not built for 16 KB pages. Google's documentation says apps updates on Google Play must support 16 KB pages **from February 1, 2027**.
  Re-check the date in the Play Console before relying on it.
- **Your phone** (and almost every current phone) uses 4 KB pages and works. 16 KB devices exist (some recent phones, and Android emulators set to 16 KB).
- **No upstream fix found:** I searched the LLamaSharp issues and did not find a 16 KB-aligned backend package. Check `nuget.org` for newer
  `LLamaSharp.Backend.Cpu.Android` versions before each release.
- **Options (pick one):**
  1. *Do not publish on Google Play yet.* Distribute the APK directly. No deadline applies.
  2. *Build llama.cpp yourself* with the Android NDK r28 or newer (it aligns to 16 KB by default) from exactly the llama.cpp version that LLamaSharp 0.30.0 expects
     (the version is in the LLamaSharp repository's README), then replace the five `.so` files. A mismatched version crashes. I can write this build script as Phase 12B.
  3. *Wait for a newer LLamaSharp release* that ships aligned libraries, then upgrade and re-run all tests.
  4. Patching the existing `.so` files with ELF tools is possible in theory. I have **not** verified it and do not recommend it for a release.
- **Check the alignment of any library** (NDK `llvm-readelf`): `llvm-readelf -lW libllama.so` - every `LOAD` line must show `Align 0x4000` (16 KB) or higher.

## 8. Licenses (verified December 2026)
| Item | License | Where checked | What the app does |
|---|---|---|---|
| LLamaSharp 0.30.0 | MIT | its LICENSE file on GitHub | notice in THIRD_PARTY_NOTICES.txt |
| llama.cpp (inside the backend package) | MIT | its LICENSE file on GitHub | notice included |
| PdfPig 0.1.16 | Apache-2.0 | its LICENSE file on GitHub | license text included |
| SQLitePCLRaw | Apache-2.0 | its LICENSE file on GitHub | license text included |
| SQLite | public domain | sqlite.org/copyright.html | mentioned |
| Microsoft.Data.Sqlite, EF Core, .NET MAUI, .NET runtime libraries, CommunityToolkit.Mvvm | MIT | each project's LICENSE file | notice included |
| Qwen3.5-0.8B, Qwen3.5-2B | Apache-2.0 | `license: apache-2.0` on both official model cards | downloaded by the user; notice shown |
| nomic-embed-text-v1.5 (GGUF) | Apache-2.0 | license shown on the nomic-ai Hugging Face repository | downloaded by the user; notice shown |

Notes: Apache-2.0 and MIT permit commercial use if the license text and copyright notices are kept (done in the app). The Qwen cards describe intended use as
prototyping and development; that is a recommendation, not a license term, but keep it in mind for how you describe the app. If you add a model or a package,
add it to `LegalCatalog.cs` and `THIRD_PARTY_NOTICES.txt` and read its license first. The unit test refuses catalog entries whose license is not on the approved list.
This table is engineering diligence, not legal advice.

## 9. Release checklist
- [ ] Application ID chosen and set; title, version set
- [ ] Minimum Android is 29; no ARM32 platform
- [ ] Permissions reduced to INTERNET and ACCESS_NETWORK_STATE; backup disabled
- [ ] Icon and splash replaced
- [ ] Privacy policy filled in and published (needed for Google Play, and good practice anywhere)
- [ ] Privacy and licenses screen reachable from Settings and shows the notices
- [ ] `dotnet test` shows 0 failed
- [ ] Signed Release APK built; signature verified with your certificate
- [ ] Release APK tested on a real phone: first run, model download, chat, documents, memory, **offline** (airplane mode)
- [ ] Test report (Phase12-TestPlan-and-Report.md) filled in with real results
- [ ] 16 KB decision made and recorded (section 7)
- [ ] Keystore backed up in two places; passwords stored safely
