using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace MobileShare {
    static class Program {
        [STAThread]
        static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ShareWindow());
        }
    }
    sealed class ShareWindow : Form {
        TextBox folder = new TextBox(), link = new TextBox();
        ComboBox address = new ComboBox();
        NumericUpDown port = new NumericUpDown();
        Button browse = new Button(), start = new Button(), copy = new Button();
        CheckBox darkTheme = new CheckBox();
        Label status = new Label();
        ShareServer server;
        readonly string themeFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MobileFileShare", "theme.txt");
        string SettingsFile { get { return Path.Combine(Path.GetDirectoryName(themeFile), "settings.dat"); } }
        void LoadSettings() {
            try {
                if (!File.Exists(SettingsFile)) return;
                byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(SettingsFile), null, DataProtectionScope.CurrentUser);
                string[] values = Encoding.UTF8.GetString(data).Split('\n');
                Array.Clear(data, 0, data.Length);
                if (values.Length != 3) return;
                if (Directory.Exists(values[0])) folder.Text = values[0];
                for (int i = 0; i < address.Items.Count; i++)
                    if (address.Items[i].ToString().Split('|')[0].Trim() == values[1]) address.SelectedIndex = i;
                int savedPort;
                if (Int32.TryParse(values[2], out savedPort) && savedPort >= 1024 && savedPort <= 65535) port.Value = savedPort;
            } catch (IOException) {} catch (UnauthorizedAccessException) {} catch (CryptographicException) {}
        }
        void SaveSettings(string ip) {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));
                byte[] data = Encoding.UTF8.GetBytes(folder.Text + "\n" + ip + "\n" + port.Value);
                byte[] encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
                Array.Clear(data, 0, data.Length); File.WriteAllBytes(SettingsFile, encrypted);
            } catch (IOException) {} catch (UnauthorizedAccessException) {} catch (CryptographicException) {}
        }
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        void ApplyTheme(bool dark) {
            Color background = dark ? Color.FromArgb(23, 26, 33) : Color.FromArgb(242, 246, 250);
            Color surface = dark ? Color.FromArgb(36, 41, 51) : Color.White;
            Color foreground = dark ? Color.FromArgb(232, 238, 247) : Color.FromArgb(25, 45, 65);
            BackColor = background; ForeColor = foreground;
            foreach (Control control in Controls) {
                control.ForeColor = foreground;
                if (control is TextBox || control is ComboBox || control is NumericUpDown) {
                    control.BackColor = surface;
                    var combo = control as ComboBox;
                    if (combo != null) combo.FlatStyle = FlatStyle.Flat;
                } else if (control is Button) {
                    control.BackColor = control == start ? Color.FromArgb(35, 103, 170) : surface;
                    control.ForeColor = control == start ? Color.White : foreground;
                    ((Button)control).FlatStyle = FlatStyle.Flat;
                    ((Button)control).FlatAppearance.BorderColor = dark ? Color.FromArgb(74, 84, 101) : Color.FromArgb(185, 199, 215);
                } else control.BackColor = background;
                if (Object.Equals(control.Tag, "warning"))
                    control.ForeColor = dark ? Color.FromArgb(255, 196, 125) : Color.FromArgb(111, 65, 22);
                if (Object.Equals(control.Tag, "title"))
                    control.ForeColor = dark ? Color.FromArgb(160, 205, 255) : Color.FromArgb(25, 55, 88);
            }
            address.Invalidate();
            if (IsHandleCreated) {
                try { int value = dark ? 1 : 0; if (DwmSetWindowAttribute(Handle, 20, ref value, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref value, 4); }
                catch (DllNotFoundException) {} catch (EntryPointNotFoundException) {}
            }
        }
        static bool Private(IPAddress ip) {
            byte[] b = ip.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                (b[0] == 192 && b[1] == 168) || b[0] == 127);
        }
        public ShareWindow() {
            Text = "Mobile File Share"; ClientSize = new Size(650, 420);
            MinimumSize = new Size(620, 450); StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(242, 246, 250); Font = new Font("Segoe UI", 10);
            var title = new Label { Text = "Mobile File Share", Font = new Font("Segoe UI", 23, FontStyle.Bold),
                Tag = "title", Location = new Point(22, 15), AutoSize = true };
            Controls.Add(title);
            darkTheme.Text = "Dark theme"; darkTheme.AutoSize = true;
            darkTheme.Location = new Point(514, 28); darkTheme.FlatStyle = FlatStyle.Flat;
            darkTheme.Checked = true;
            try { if (File.Exists(themeFile)) darkTheme.Checked = File.ReadAllText(themeFile).Trim() != "light"; } catch (IOException) {} catch (UnauthorizedAccessException) {}
            Controls.Add(darkTheme);
            var sub = new Label { Text = "Share a selected folder with a phone on your trusted Wi-Fi.",
                Location = new Point(24, 65), AutoSize = true };
            Controls.Add(sub);
            LabelAt("1   Shared folder", 24, 101);
            folder.SetBounds(24, 127, 490, 28); folder.ReadOnly = true; Controls.Add(folder);
            browse.Text = "Browse…"; browse.SetBounds(523, 125, 103, 31); Controls.Add(browse);
            browse.Click += delegate {
                using (var dialog = new FolderBrowserDialog()) {
                    dialog.Description = "Select a folder to share";
                    dialog.ShowNewFolderButton = false;
                    if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
                }
            };
            LabelAt("2   Network address", 24, 169);
            address.SetBounds(24, 195, 350, 30); address.DropDownStyle = ComboBoxStyle.DropDownList; Controls.Add(address);
            address.DrawMode = DrawMode.OwnerDrawFixed;
            address.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                if (e.Index < 0) return;
                bool dark = darkTheme.Checked;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                Color bg = selected ? Color.FromArgb(35, 103, 170) : dark ? Color.FromArgb(36, 41, 51) : Color.White;
                using (var brush = new SolidBrush(bg)) e.Graphics.FillRectangle(brush, e.Bounds);
                TextRenderer.DrawText(e.Graphics, address.Items[e.Index].ToString(), e.Font, e.Bounds,
                    selected || dark ? Color.White : Color.FromArgb(25,45,65), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            try {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var item in nic.GetIPProperties().UnicastAddresses) {
                        var ip = item.Address;
                        if (ip.AddressFamily == AddressFamily.InterNetwork && Private(ip) && !IPAddress.IsLoopback(ip))
                            address.Items.Add(ip.ToString() + " | " + nic.Name);
                    }
                }
            } catch (NetworkInformationException) {}
            address.Items.Add("127.0.0.1 | This PC only"); address.SelectedIndex = 0;
            LabelAt("Port", 392, 169);
            port.Minimum = 1024; port.Maximum = 65535; port.Value = 8000; port.SetBounds(392, 195, 100, 30); Controls.Add(port);
            start.Text = "Start sharing"; start.SetBounds(505, 193, 121, 34);
            start.BackColor = Color.FromArgb(27, 78, 123); start.ForeColor = Color.White; Controls.Add(start);
            start.Click += Toggle;
            LabelAt("3   Permanent private link", 24, 242);
            link.SetBounds(24, 268, 490, 28); link.ReadOnly = true; Controls.Add(link);
            copy.Text = "Copy link"; copy.Enabled = false; copy.SetBounds(523, 266, 103, 31); Controls.Add(copy);
            copy.Click += delegate { try { Clipboard.SetText(link.Text); status.Text = "Link copied. Open it on your phone."; } catch { status.Text = "Clipboard unavailable. Select and copy the link."; } };
            status.SetBounds(24, 307, 602, 34); status.Text = "Sharing is off."; Controls.Add(status);
            var warning = new Label { Text = "HTTP is unencrypted. Use only trusted private networks. Anyone with the link can download files. Stop sharing when finished.",
                Tag = "warning", Location = new Point(24, 353), Size = new Size(600, 54) };
            Controls.Add(warning);
            LoadSettings();
            ApplyTheme(darkTheme.Checked);
            HandleCreated += delegate { ApplyTheme(darkTheme.Checked); };
            darkTheme.CheckedChanged += delegate {
                ApplyTheme(darkTheme.Checked);
                try { Directory.CreateDirectory(Path.GetDirectoryName(themeFile)); File.WriteAllText(themeFile, darkTheme.Checked ? "dark" : "light"); }
                catch (IOException) {} catch (UnauthorizedAccessException) {}
            };
            FormClosed += delegate { if (server != null) server.Dispose(); };
        }
        void LabelAt(string text, int x, int y) {
            Controls.Add(new Label { Text = text, Location = new Point(x,y), AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold) });
        }
        void Toggle(object sender, EventArgs args) {
            if (server != null) {
                server.Dispose(); server = null; link.Clear(); copy.Enabled = false;
                folder.Enabled = browse.Enabled = address.Enabled = port.Enabled = true;
                start.Text = "Start sharing"; status.Text = "Sharing stopped."; return;
            }
            if (!Directory.Exists(folder.Text)) { status.Text = "Choose a folder first."; return; }
            try {
                var ip = IPAddress.Parse(address.SelectedItem.ToString().Split('|')[0].Trim());
                server = new ShareServer(folder.Text, ip, (int)port.Value, PermanentLink.ForFolder(folder.Text));
                SaveSettings(ip.ToString());
                link.Text = server.Url; copy.Enabled = true; start.Text = "Stop sharing";
                folder.Enabled = browse.Enabled = address.Enabled = port.Enabled = false;
                status.Text = IPAddress.IsLoopback(ip) ? "Running on this PC only." : "Sharing is active. Open the full link on your phone.";
            } catch (Exception ex) { status.Text = "Could not start: " + ex.Message; }
        }
    }
}
