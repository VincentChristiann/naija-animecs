# Building the Android app (APK)

Godot's C# Android export is marked **experimental** in 4.8. It works for debug APKs; test on a real phone.
The project already contains an `Android` export preset (`NaijaAnimecs/export_presets.cfg`) and app icons.

## One-time setup (Windows)
1. **JDK 17**: install Eclipse Temurin 17 (adoptium.net). Remember the install folder.
2. **Android SDK**: install *Android Studio* (it bundles the SDK) or the command-line tools. In Android Studio:
   *More Actions > SDK Manager*: install **Android SDK Platform 35**, **Build-Tools 35.0.1** (or the version Godot asks for),
   **Platform-Tools** and **Command-line Tools (latest)**.
3. **Export templates**: in Godot, *Editor > Manage Export Templates > Download and Install*
   (pick the **.NET / mono** templates for 4.8).
4. **Editor settings**: *Editor > Editor Settings > Export > Android*: set
   *Java SDK Path* (the JDK folder) and *Android SDK Path* (usually `C:\Users\<you>\AppData\Local\Android\Sdk`).
5. **Debug keystore** (one command, any folder):
   ```
   keytool -keyalg RSA -genkeypair -alias androiddebugkey -keypass android -keystore debug.keystore -storepass android -dname "CN=Android Debug,O=Android,C=US" -validity 9999 -deststoretype pkcs12
   ```
   Then in Editor Settings > Export > Android set *Debug Keystore* to that file, user `androiddebugkey`, password `android`.

## Build and install
1. Phone: enable *Developer options* and *USB debugging*, plug it in, accept the prompt.
2. In Godot: **Project > Export...**, choose **Android**, click **Export Project** (tick *Export With Debug*), save as `build/NaijaAnimecs.apk`.
   Or use the one-click **Android icon** at the top right of the editor to build and run straight on the phone.
3. Or copy the APK to the phone and open it (allow "install unknown apps").

## If something fails
- *"export template only supports 'netX.0'"*: open `NaijaAnimecs/NaijaAnimecs.csproj` and set `<TargetFramework>` to the version in the message.
- *"Unable to find Android SDK package ..."*: install that package in the SDK Manager.
- Black screen or crash on launch: connect the phone and run `adb logcat -s godot` and send the output.
- Releasing to Google Play needs a *release* keystore (keep it private and backed up), `version/code` bumped each upload and an `.aab` (turn on *Use Gradle Build* and install the Android build template first). That is beyond this guide.
