Mobile File Share for Android
============================
This is a companion to the Windows Mobile File Share app.
Android 10 (API 29) or newer is required.

1. Start sharing in the Windows app.
2. Connect Android and Windows to the same trusted Wi-Fi network.
3. Copy the full Windows link and paste it into the Android app.
4. Tap Save & connect. Files download to Downloads/MobileFileShare.

The app saves the link using Android Keystore encryption. It requests
Internet access only and uses Android scoped storage for downloads.
The app only connects to private IPv4 links from the Windows app.
HTTP traffic is unencrypted. Use a trusted network. Sharing must be running.
If the PC's IP or port changes, paste the new link.

Build
Install JDK 17, Android SDK Platform 35 and Build Tools 35.0.0.
Set JAVA_HOME and ANDROID_HOME. Run: python build.py
This produces build/aligned.apk. Sign it with your own key using apksigner.
Keep your signing key private and backed up. Android updates require the
same signing key used for the previously installed version.

The supplied APK is signed with a local development key. Its signature was
verified and URL validation was tested on the JVM. Physical Android device
testing has not been performed.
