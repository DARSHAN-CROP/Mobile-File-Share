MOBILE FILE SHARE — Windows desktop app
======================================

Requirements
Windows 10/11 with .NET Framework 4.x enabled (normally included).
No Python, XAMPP or additional packages are needed to run the EXE.
Android phones use their browser. No Android APK is included.

How to use
1. Extract this ZIP and open MobileFileShare.exe.
2. Browse and choose the specific folder you want to share.
3. Choose the private Wi-Fi IPv4 address for your PC. The phone and PC
   must be on the same trusted network. Leave the port at 8000 unless busy.
4. Click Start sharing, then Copy link. Open the complete link on the phone.
5. Browse folders, search the current folder, preview supported images/text,
   download individual files, or download a folder as ZIP.
6. Click Stop sharing when finished. Closing the app also stops sharing.

Permanent links
The same folder gets the same private token for the same Windows user.
The token is derived from a key protected by Windows DPAPI in
%LOCALAPPDATA%\MobileFileShare\link-key.dat. Keep this file to retain links.
The full URL stays the same when the network IP and port also stay the same.
Sharing must be running for the link to work. Links from older versions
were temporary and will change once when you switch to this version.
Different folders have different tokens. Treat permanent links as passwords.
The app remembers the last folder, network address and port for your user.
It never starts sharing automatically.

Theme
Dark theme is enabled by default. Use the Dark theme checkbox in the
Windows window to switch to light. The desktop preference is saved in
LocalAppData\MobileFileShare\theme.txt. The mobile browser page also has
a Light theme / Dark theme link. Its choice follows the page links during
that browsing session. Opening the original sharing URL starts in dark mode.

Security and limitations
Sharing is read-only and requires a random link generated each session.
The app blocks path traversal and skips filesystem links/junctions.
Anyone with the link and network access can download the selected files.
HTTP traffic is unencrypted. Use only on a trusted private network, never
forward the port to the internet, and never select a folder with secrets
you do not intend to share. The app does not change firewall settings.
Windows may show a firewall prompt or an unsigned-app warning. Do not bypass
security warnings. Review the included source or have it independently
verified and signed if your environment requires it.
Files can change while a download is in progress. ZIP creation uses temporary
disk space. Network connectivity depends on the router and firewall.

Verification
The included source was compiled with the Windows .NET Framework compiler.
Server integration tests cover listing, search, downloads, previews, ZIP,
invalid tokens, traversal, HTML escaping and read-only HTTP methods.
Tests used loopback on Windows. Physical Android and Wi-Fi/firewall behavior
have not been tested. No claim of zero security risk is made.

Source
Program.cs        Windows desktop interface
ShareServer.cs    Local file-sharing server
ServerTests.cs    Automated integration tests
build.cmd         Rebuild and run tests with .NET Framework compiler
