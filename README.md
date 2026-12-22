# Mobile File Share

Share a selected Windows folder with an Android companion over a trusted
local network. The Windows app hosts read-only file listings, previews,
search and ZIP downloads. The Android app saves the Windows link securely
and downloads files to Downloads/MobileFileShare.

## Download and run

1. Open `downloads/MobileFileShare-Windows.exe` on Windows 10/11.
2. Select a folder, network address and port, then start sharing.
3. Install `downloads/MobileFileShare-Android.apk` on Android 10 or newer.
4. Paste the complete Windows link into the Android app and select Save & connect.

The link token stays the same for a folder and Windows user. The full URL
also depends on the PC's IP address and port. Sharing must be running.
Older temporary links change when moving to this version.

## Source and testing

* `windows/` contains the C# desktop app and server. Run `build.cmd` with
  the Windows .NET Framework compiler available.
* `android/` contains the Java Android companion. See its README for build
  and signing instructions.

Windows server tests and Android URL validation tests were run during the
build. Physical Android device testing remains outstanding.

## Security

HTTP is unencrypted. Use only on a trusted private network and never forward
the port to the internet. Anyone with the link and network access can read
the shared files. The Windows executable is unsigned. The APK uses a local
development signing key. Signing keys and private settings are excluded.
