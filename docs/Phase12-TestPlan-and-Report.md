# Phase 12 - Test plan and report (Offline AI Assistant)

How to use this file: run every test on the **signed Release build** installed on a real phone. Fill the *Result* column with PASS, FAIL or a measured value,
and write what you saw in *Notes*. Rows marked **Seen** were observed on your phone during development (from your screenshots and messages). They were not
repeated on a Release build, so repeat them. Nothing is marked PASS here unless you reported it.

Phone used so far: Xiaomi phone, 8 GB class, Android version: ______ (Settings > About phone), app build: Debug.

## 1. Compatibility
| # | Test | Steps | Expected | Result | Notes |
|---|---|---|---|---|---|
| C1 | Android 10 phone or emulator (API 29) | Install the Release APK, run the setup wizard | Installs and starts; wizard shows compatibility and offers a model that fits | | |
| C2 | Newest Android phone | same | same | | |
| C3 | 6 GB RAM phone | Setup wizard, download the 0.8B model, chat | Wizard recommends the Fast model; no crash while chatting | | |
| C4 | 8 GB or more RAM phone | download the 2B model, chat | Both models load and answer | Seen (Debug): 2B works | |
| C5 | Low free storage (less than the model size) | Start a model download | Clear "not enough storage" message before downloading; nothing half-written | | |
| C6 | Unsupported device (Android 9 or below, or under 4 GB RAM) | Install is blocked by Android, or the wizard says unsupported | No crash; clear message | | |
| C7 | 16 KB page-size device (emulator "Pixel 8 (16 KB)" image) | Install and start | Starts, or fails with a clear reason. Record it; see release guide section 7 | | |

## 2. Offline behavior
| # | Test | Steps | Expected | Result | Notes |
|---|---|---|---|---|---|
| O1 | First launch, internet on | Setup wizard, download, verify | Model verified, "ready" | Seen (Debug) | |
| O2 | Chat offline | Airplane mode, new chat, ask 3 questions | Answers; no error about the network | Seen (Debug) | |
| O3 | Restart offline | Force-stop the app, airplane mode, reopen | Opens straight into the chat, conversations still there | | |
| O4 | Conversation history offline | open History, rename, delete | Works | Seen (Debug) | |
| O5 | Import documents offline | Import a TXT, MD and PDF | Imported; duplicates detected | Seen (Debug) | |
| O6 | Document search offline | Index a document, ask a question about it | Answer with a Sources line | Seen (Debug) | |
| O7 | Memory offline | "Remember that ...", ask, switch off, ask again | Remembers; forgets when switched off | Seen (Debug) | |
| O8 | Privacy screen offline | Settings > Privacy and licenses > Show the full license texts | Text appears (links need internet, text does not) | | |
| O9 | Nothing goes online by itself | Airplane mode off, use the app 10 minutes without downloading; check Settings > Data usage for the app | Data usage stays near 0 | | |

## 3. Performance (record numbers; compare between phones)
Measure with the Release build, phone at room temperature, battery above 50 %, other apps closed.

| # | Measure | How | Result | Notes |
|---|---|---|---|---|
| P1 | Cold start to first screen | `adb shell am start -W -n <package>/<activity>` (find the activity: `adb shell cmd package resolve-activity --brief <package>`); read TotalTime | ___ ms | |
| P2 | Model load time (0.8B / 2B) | Send the first message after a restart; the status shows "loading" | ___ s / ___ s | |
| P3 | Short chat: first text (continuing chat) | The diagnostic line "First text after" on the second message | Seen (Debug, 2B): 4.4 to 4.6 s | |
| P4 | Reply speed | Count words in a long reply / seconds; or use token info if shown | ___ tokens/s | |
| P5 | Re-reading speed (fresh session) | Diagnostic "First text after" with "started fresh (N tokens)" | Seen (Debug, 2B): about 4.4 to 9 tokens/s (325 tokens in 74 s; 155 tokens in 17 s) | |
| P6 | Document question | Diagnostic line with Document search | Seen (Debug, 2B): 74 s first text; search 0.4 to 0.8 s | |
| P7 | Indexing speed | Documents tab: time for N passages | ___ passages in ___ s (document of ___ pages) | |
| P8 | Memory use | `adb shell dumpsys meminfo <package>` after loading the 2B model: read TOTAL PSS | ___ MB | |
| P9 | Battery | Settings > Battery > usage for the app after 15 minutes of chatting | ___ % | |
| P10 | Storage use | Documents tab shows document size; Models tab shows model sizes; Settings > Apps > Storage | ___ MB total | |
| P11 | Large document | Import a 20 MB PDF and a 5 MB TXT; index; ask | No crash; progress and Stop work | | |
| P12 | Temperature | Touch test after 10 minutes of generation | Warm, not too hot to hold | | |

## 4. Reliability
| # | Test | Steps | Expected | Result | Notes |
|---|---|---|---|---|---|
| R1 | Interrupted download (network) | Start the 2B download, switch on airplane mode at 30 % | Clear error; Retry resumes or restarts cleanly | | |
| R2 | Interrupted download (app killed) | Start download, force-stop the app, reopen | Download state recovered; no corrupt model listed as ready | | |
| R3 | Corrupted model file | Models tab > Verify on a model after changing one byte of the file (adb, debug device) | Verification fails; model not used | | |
| R4 | Wrong model file imported | Import a random .gguf or a renamed file | Rejected with a message | | |
| R5 | Failed document import | Import a renamed image as .pdf, an empty .txt, a password-protected PDF | Friendly message each time; no half-imported document | Covered by unit tests; repeat on device | |
| R6 | Interrupted indexing | Start indexing a large PDF, press Stop, then restart | "Partly indexed", continues where it stopped | | |
| R7 | App killed during a reply | Force-stop while generating, reopen | No crash; the conversation opens; the unfinished reply is absent or marked stopped | | |
| R8 | Phone call or Home during a reply | Press Home mid-reply and return | Reply stopped cleanly or continues; no crash | | |
| R9 | Low memory | Open several heavy apps, return to the app with the 2B model | App recovers or shows a clear message; no data loss | | |
| R10 | Storage full during import | Fill the phone storage, import a PDF | Friendly error; no corrupt files | | |
| R11 | Database upgrade | Install the previous build, create data, install the new build over it | All conversations, documents and memories still there (a backup file is made) | | |
| R12 | Database migration failure | Covered by unit tests (MigrationTests: failing migration rolls back) | | PASS in unit tests | |

## 5. Privacy and security checks
| # | Test | Expected | Result |
|---|---|---|---|
| S1 | Only INTERNET and ACCESS_NETWORK_STATE permissions in the merged manifest | yes | |
| S2 | Android backup disabled (`adb shell dumpsys package <package>` shows no ALLOW_BACKUP flag) | yes | |
| S3 | No data outside the app's private folder (no models or documents in Downloads) | yes | |
| S4 | Documents and chats are not readable by other apps (`adb shell run-as <package>` fails on a Release build) | fails (good) | |
| S5 | Signing key not in the project folder or source control | yes | |

## 6. Known limitations (as of this build)
- The 2B model needs about 40 to 75 seconds before the first word when the chat has to be re-read (after memory changes, document questions, or switching chats). The phone reads about 4 to 9 tokens per second.
- Document questions answer from one short passage per question and ignore earlier messages, to keep waiting time down.
- Scanned (image-only) PDFs are not supported: there is no OCR.
- Document search and memory selection do not understand meaning for facts beyond the 800-character memory limit (newest facts win).
- English only for document search (the search model is English).
- 16 KB page size: the AI engine libraries are not 16 KB aligned (release guide section 7). Not suitable for Google Play updates after the deadline until resolved.
- The app has no automatic update check and no backup or sync, by design.
- Sources shown under a reply are not saved with the conversation.
- AI models can be wrong. The Qwen model cards describe their intended use as prototyping and development.

## 7. Verdict
Do not write "release ready" until: every Compatibility, Offline and Reliability row is PASS or has an accepted note; the Release APK passed section 6 of the release guide; the privacy policy is filled in and published; and the 16 KB decision is recorded.

Tested by: ____________  Date: ____________  Build version: ____________
