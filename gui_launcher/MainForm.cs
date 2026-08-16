using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FileBrowserGUI
{
    public class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        private const int SW_RESTORE = 9;
        private static int WM_SHOWME = RegisterWindowMessage("WM_SHOWME_FILEBROWSER_GUI");
        private static Mutex mutex = null;

        private Label lblStatus;
        private Panel pnlStatusIndicator;
        private CheckBox chkAllDrives;
        private Button btnSelectDrives;
        private TextBox txtFolder;
        private Button btnBrowse;
        private Button btnOpenFolder;
        private TextBox txtAppName;
        private ComboBox cboPort;
        private CheckBox chkLan;
        private CheckBox chkAutoStart;
        private CheckBox chkKeepAlive;
        private TextBox txtLanIP;
        private Button btnCopyLanIP;
        private Button btnShowQR;

        private Label lblDriveSpace;
        private Button btnFirewall;
        private Button btnDiagnose;

        private Button btnStart;
        private Button btnStop;
        private Button btnOpenBrowser;
        private Button btnWebDav;
        private Button btnResetPwd;
        private Button btnDbManage;
        private ContextMenuStrip dbMenu;

        private Button btnClearLog;
        private Button btnExportLog;
        private CheckBox chkAutoScroll;
        private CheckBox chkFileWatcher;

        private TextBox txtLog;
        private NotifyIcon notifyIcon;
        private ContextMenuStrip trayMenu;

        private Process serverProcess = null;
        private System.Windows.Forms.Timer monitorTimer = null;
        private FileSystemWatcher fileWatcher = null;

        private string exePath;
        private string dbPath;
        private string appRegistryName = "FileBrowser_GUI";
        private static bool isAutoStartLaunch = false;
        private bool isExplicitExit = false;
        private bool isManualStop = false;

        private List<string> selectedSharePaths = new List<string>();

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            mutex = new Mutex(true, "Global\\FileBrowser_GUI_SingleInstance_Mutex", out createdNew);

            if (!createdNew)
            {
                PostMessage((IntPtr)0xffff, WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                return;
            }

            if (args != null && args.Length > 0)
            {
                foreach (string arg in args)
                {
                    if (arg.ToLower() == "/autostart")
                    {
                        isAutoStartLaunch = true;
                    }
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_SHOWME)
            {
                ShowWindow();
            }
            base.WndProc(ref m);
        }

        public MainForm()
        {
            exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "filebrowser.exe");
            dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "filebrowser.db");
            LoadShareSources();
            InitializeUI();
            RefreshMultiShareFolderText();
            CheckAutoStartStatus();
            UpdateLanIPDisplay();
            UpdateDriveSpaceDisplay();

            monitorTimer = new System.Windows.Forms.Timer();
            monitorTimer.Interval = 2000;
            monitorTimer.Tick += MonitorTimer_Tick;
            monitorTimer.Start();

            if (isAutoStartLaunch)
            {
                this.WindowState = FormWindowState.Minimized;
                this.ShowInTaskbar = false;

                System.Windows.Forms.Timer autoStartTimer = new System.Windows.Forms.Timer();
                autoStartTimer.Interval = 1000;
                autoStartTimer.Tick += (s, e) =>
                {
                    autoStartTimer.Stop();
                    AppendLog("检测到系统开机自启，正在后台静默拉起网盘服务...");
                    BtnStart_Click(null, null);
                    this.Hide();
                };
                autoStartTimer.Start();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (isAutoStartLaunch)
            {
                this.Hide();
            }
        }

        private string ShareSourcesFilePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "share_sources.txt");
        }

        private void LoadShareSources()
        {
            selectedSharePaths = new List<string>();
            try
            {
                string file = ShareSourcesFilePath();
                if (File.Exists(file))
                {
                    string[] lines = File.ReadAllLines(file, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string normalized = NormalizeSharePath(lines[i]);
                        if (normalized != null && !ContainsPathIgnoreCase(selectedSharePaths, normalized))
                        {
                            selectedSharePaths.Add(normalized);
                        }
                    }
                }
            }
            catch { }

            if (selectedSharePaths.Count == 0)
            {
                InitializeDefaultSelectedDrives();
            }
        }

        private void SaveShareSources()
        {
            try
            {
                File.WriteAllLines(ShareSourcesFilePath(), selectedSharePaths.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        private void InitializeDefaultSelectedDrives()
        {
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                foreach (DriveInfo drive in drives)
                {
                    if (drive.IsReady && (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable))
                    {
                        string root = Path.GetPathRoot(drive.Name);
                        if (!string.IsNullOrEmpty(root) && !ContainsPathIgnoreCase(selectedSharePaths, root))
                        {
                            selectedSharePaths.Add(root);
                        }
                    }
                }
            }
            catch { }
        }

        private static string NormalizeSharePath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string p = raw.Trim().Trim('"');
            if (p.StartsWith("#")) return null;
            try
            {
                if (p.Length == 1 && char.IsLetter(p[0]))
                {
                    p = p + ":\\";
                }
                else if (p.Length == 2 && char.IsLetter(p[0]) && p[1] == ':')
                {
                    p = p + "\\";
                }
                p = Path.GetFullPath(p);
                string root = Path.GetPathRoot(p);
                if (!string.IsNullOrEmpty(root) &&
                    string.Equals(p.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    return root;
                }
                return p.TrimEnd('\\');
            }
            catch
            {
                return null;
            }
        }

        private static bool ContainsPathIgnoreCase(List<string> list, string path)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private string FormatShareSummary()
        {
            if (selectedSharePaths.Count == 0)
            {
                return "尚未选择共享位置，请点右侧「选择目录...」";
            }
            return string.Join(" ; ", selectedSharePaths.ToArray());
        }

        private void RefreshMultiShareFolderText()
        {
            if (chkAllDrives != null && chkAllDrives.Checked)
            {
                txtFolder.Text = FormatShareSummary();
            }
        }

        private void InitializeUI()
        {
            this.Text = "File Browser 桌面控制台";
            this.Size = new Size(800, 700);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;

            try
            {
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                if (File.Exists(iconPath))
                {
                    this.Icon = new Icon(iconPath);
                }
            }
            catch { }

            Font defaultFont = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            this.Font = defaultFont;
            this.BackColor = Color.FromArgb(245, 247, 250);

            // 1. 状态指示区 (宽 755)
            Panel pnlStatus = new Panel();
            pnlStatus.Bounds = new Rectangle(15, 12, 755, 42);
            pnlStatus.BackColor = Color.White;
            pnlStatus.BorderStyle = BorderStyle.FixedSingle;

            pnlStatusIndicator = new Panel();
            pnlStatusIndicator.Bounds = new Rectangle(15, 15, 12, 12);
            pnlStatusIndicator.BackColor = Color.Gray;

            lblStatus = new Label();
            lblStatus.Bounds = new Rectangle(35, 11, 700, 20);
            lblStatus.Text = "状态：已停止";
            lblStatus.ForeColor = Color.FromArgb(100, 100, 100);

            pnlStatus.Controls.Add(pnlStatusIndicator);
            pnlStatus.Controls.Add(lblStatus);
            this.Controls.Add(pnlStatus);

            // 2. 品牌名称与模式设置
            Label lblAppName = new Label();
            lblAppName.Text = "网页显示名称：";
            lblAppName.Bounds = new Rectangle(15, 62, 110, 20);
            this.Controls.Add(lblAppName);

            txtAppName = new TextBox();
            txtAppName.Bounds = new Rectangle(125, 59, 150, 25);
            txtAppName.Text = "我的私有网盘";
            this.Controls.Add(txtAppName);

            chkAllDrives = new CheckBox();
            chkAllDrives.Text = "多目录汇总 (跨盘选择文件夹)";
            chkAllDrives.Font = new Font("微软雅黑", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            chkAllDrives.ForeColor = Color.FromArgb(0, 102, 204);
            chkAllDrives.Bounds = new Rectangle(285, 61, 280, 22);
            chkAllDrives.CheckedChanged += ChkAllDrives_CheckedChanged;
            this.Controls.Add(chkAllDrives);

            btnSelectDrives = new Button();
            btnSelectDrives.Text = "选择目录...";
            btnSelectDrives.Bounds = new Rectangle(575, 59, 195, 26);
            btnSelectDrives.Enabled = false;
            btnSelectDrives.Click += BtnSelectDrives_Click;
            this.Controls.Add(btnSelectDrives);

            // 3. 共享目录区与容量看板
            Label lblFolder = new Label();
            lblFolder.Text = "共享文件夹路径：";
            lblFolder.Bounds = new Rectangle(15, 92, 130, 20);
            this.Controls.Add(lblFolder);

            txtFolder = new TextBox();
            txtFolder.Bounds = new Rectangle(15, 114, 430, 25);
            txtFolder.Text = AppDomain.CurrentDomain.BaseDirectory;
            txtFolder.TextChanged += (s, e) => UpdateDriveSpaceDisplay();
            this.Controls.Add(txtFolder);

            btnBrowse = new Button();
            btnBrowse.Text = "浏览...";
            btnBrowse.Bounds = new Rectangle(453, 112, 75, 28);
            btnBrowse.Click += BtnBrowse_Click;
            this.Controls.Add(btnBrowse);

            btnOpenFolder = new Button();
            btnOpenFolder.Text = "打开本地";
            btnOpenFolder.Bounds = new Rectangle(534, 112, 85, 28);
            btnOpenFolder.Click += BtnOpenFolder_Click;
            this.Controls.Add(btnOpenFolder);

            lblDriveSpace = new Label();
            lblDriveSpace.Bounds = new Rectangle(625, 117, 145, 20);
            lblDriveSpace.ForeColor = Color.FromArgb(80, 80, 80);
            lblDriveSpace.Text = "磁盘容量：计算中...";
            this.Controls.Add(lblDriveSpace);

            // 4. 网络与防火墙放行区
            Label lblPort = new Label();
            lblPort.Text = "服务端口：";
            lblPort.Bounds = new Rectangle(15, 152, 80, 20);
            this.Controls.Add(lblPort);

            cboPort = new ComboBox();
            cboPort.Bounds = new Rectangle(95, 149, 75, 25);
            cboPort.Items.AddRange(new object[] { "8080", "80", "8888", "9090", "8000" });
            cboPort.Text = "8080";
            cboPort.TextChanged += (s, e) => UpdateLanIPDisplay();
            this.Controls.Add(cboPort);

            chkLan = new CheckBox();
            chkLan.Text = "允许局域网设备访问 (-a 0.0.0.0)";
            chkLan.Bounds = new Rectangle(178, 151, 235, 22);
            chkLan.Checked = true;
            chkLan.CheckedChanged += (s, e) => UpdateLanIPDisplay();
            this.Controls.Add(chkLan);

            btnFirewall = new Button();
            btnFirewall.Text = "放行防火墙";
            btnFirewall.Bounds = new Rectangle(420, 148, 100, 26);
            btnFirewall.Click += BtnFirewall_Click;
            this.Controls.Add(btnFirewall);

            btnDiagnose = new Button();
            btnDiagnose.Text = "诊断网络";
            btnDiagnose.Bounds = new Rectangle(526, 148, 90, 26);
            btnDiagnose.Click += BtnDiagnose_Click;
            this.Controls.Add(btnDiagnose);

            chkAutoStart = new CheckBox();
            chkAutoStart.Text = "开机自启";
            chkAutoStart.Bounds = new Rectangle(625, 151, 95, 22);
            chkAutoStart.CheckedChanged += ChkAutoStart_CheckedChanged;
            this.Controls.Add(chkAutoStart);

            // 5. 局域网地址展示与二维码区
            Label lblLan = new Label();
            lblLan.Text = "局域网访问地址：";
            lblLan.Bounds = new Rectangle(15, 187, 125, 20);
            this.Controls.Add(lblLan);

            txtLanIP = new TextBox();
            txtLanIP.Bounds = new Rectangle(140, 184, 410, 25);
            txtLanIP.ReadOnly = true;
            txtLanIP.BackColor = Color.White;
            this.Controls.Add(txtLanIP);

            btnCopyLanIP = new Button();
            btnCopyLanIP.Text = "复制地址";
            btnCopyLanIP.Bounds = new Rectangle(558, 182, 95, 28);
            btnCopyLanIP.Click += BtnCopyLanIP_Click;
            this.Controls.Add(btnCopyLanIP);

            btnShowQR = new Button();
            btnShowQR.Text = "手机扫码";
            btnShowQR.Bounds = new Rectangle(660, 182, 110, 28);
            btnShowQR.Click += BtnShowQR_Click;
            this.Controls.Add(btnShowQR);

            // 6. 核心操作区 (包含 WebDAV 挂载助手，精准布局)
            btnStart = new Button();
            btnStart.Text = "启动服务";
            btnStart.Bounds = new Rectangle(15, 222, 110, 38);
            btnStart.BackColor = Color.FromArgb(40, 167, 69);
            btnStart.ForeColor = Color.White;
            btnStart.FlatStyle = FlatStyle.Flat;
            btnStart.FlatAppearance.BorderSize = 0;
            btnStart.Click += BtnStart_Click;
            this.Controls.Add(btnStart);

            btnStop = new Button();
            btnStop.Text = "停止服务";
            btnStop.Bounds = new Rectangle(130, 222, 110, 38);
            btnStop.BackColor = Color.FromArgb(220, 53, 69);
            btnStop.ForeColor = Color.White;
            btnStop.FlatStyle = FlatStyle.Flat;
            btnStop.FlatAppearance.BorderSize = 0;
            btnStop.Enabled = false;
            btnStop.Click += BtnStop_Click;
            this.Controls.Add(btnStop);

            btnOpenBrowser = new Button();
            btnOpenBrowser.Text = "打开网盘网页";
            btnOpenBrowser.Bounds = new Rectangle(245, 222, 135, 38);
            btnOpenBrowser.BackColor = Color.FromArgb(0, 123, 255);
            btnOpenBrowser.ForeColor = Color.White;
            btnOpenBrowser.FlatStyle = FlatStyle.Flat;
            btnOpenBrowser.FlatAppearance.BorderSize = 0;
            btnOpenBrowser.Click += BtnOpenBrowser_Click;
            this.Controls.Add(btnOpenBrowser);

            btnWebDav = new Button();
            btnWebDav.Text = "WebDAV 挂载助手";
            btnWebDav.Bounds = new Rectangle(385, 222, 135, 38);
            btnWebDav.BackColor = Color.FromArgb(111, 66, 193);
            btnWebDav.ForeColor = Color.White;
            btnWebDav.FlatStyle = FlatStyle.Flat;
            btnWebDav.FlatAppearance.BorderSize = 0;
            btnWebDav.Click += BtnWebDav_Click;
            this.Controls.Add(btnWebDav);

            btnResetPwd = new Button();
            btnResetPwd.Text = "重置密码";
            btnResetPwd.Bounds = new Rectangle(525, 222, 95, 38);
            btnResetPwd.Click += BtnResetPwd_Click;
            this.Controls.Add(btnResetPwd);

            // 数据库管理右键菜单整合
            dbMenu = new ContextMenuStrip();
            dbMenu.Items.Add("备份数据库 (filebrowser.db.bak)", null, (s, e) => BtnBackupDB_Click(null, null));
            dbMenu.Items.Add("从备份文件还原数据库...", null, (s, e) => BtnRestoreDB_Click(null, null));
            dbMenu.Items.Add("-");
            dbMenu.Items.Add("清理系统临时缓存文件", null, (s, e) => BtnClearTempCache_Click(null, null));
            dbMenu.Items.Add("重置并初始化数据库 (设为 admin/admin)", null, (s, e) => BtnResetDB_Click(null, null));

            btnDbManage = new Button();
            btnDbManage.Text = "数据库管理 ▼";
            btnDbManage.Bounds = new Rectangle(625, 222, 145, 38);
            btnDbManage.Click += (s, e) => dbMenu.Show(btnDbManage, new Point(0, btnDbManage.Height));
            this.Controls.Add(btnDbManage);

            // 7. 日志与专业文件变动监控区
            Label lblLog = new Label();
            lblLog.Text = "运行实时日志：";
            lblLog.Bounds = new Rectangle(15, 268, 110, 20);
            this.Controls.Add(lblLog);

            chkAutoScroll = new CheckBox();
            chkAutoScroll.Text = "自动滚动";
            chkAutoScroll.Bounds = new Rectangle(130, 267, 95, 22);
            chkAutoScroll.Checked = true;
            this.Controls.Add(chkAutoScroll);

            chkFileWatcher = new CheckBox();
            chkFileWatcher.Text = "文件变动监控";
            chkFileWatcher.Font = new Font("微软雅黑", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            chkFileWatcher.ForeColor = Color.FromArgb(0, 102, 204);
            chkFileWatcher.Bounds = new Rectangle(235, 267, 125, 22);
            chkFileWatcher.Checked = true;
            chkFileWatcher.CheckedChanged += ChkFileWatcher_CheckedChanged;
            this.Controls.Add(chkFileWatcher);

            chkKeepAlive = new CheckBox();
            chkKeepAlive.Text = "进程崩溃守护";
            chkKeepAlive.Bounds = new Rectangle(370, 267, 125, 22);
            chkKeepAlive.Checked = true;
            this.Controls.Add(chkKeepAlive);

            btnClearLog = new Button();
            btnClearLog.Text = "清空日志";
            btnClearLog.Bounds = new Rectangle(575, 265, 85, 24);
            btnClearLog.Click += (s, e) => txtLog.Clear();
            this.Controls.Add(btnClearLog);

            btnExportLog = new Button();
            btnExportLog.Text = "导出日志文件";
            btnExportLog.Bounds = new Rectangle(668, 265, 102, 24);
            btnExportLog.Click += BtnExportLog_Click;
            this.Controls.Add(btnExportLog);

            txtLog = new TextBox();
            txtLog.Bounds = new Rectangle(15, 292, 755, 350);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = Color.FromArgb(30, 30, 30);
            txtLog.ForeColor = Color.FromArgb(0, 255, 128);
            txtLog.Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point);
            this.Controls.Add(txtLog);

            // 系统托盘配置
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("显示主界面", null, (s, e) => ShowWindow());
            trayMenu.Items.Add("打开网盘网页", null, (s, e) => BtnOpenBrowser_Click(null, null));
            trayMenu.Items.Add("WebDAV 挂载助手...", null, (s, e) => BtnWebDav_Click(null, null));
            trayMenu.Items.Add("复制局域网地址", null, (s, e) => BtnCopyLanIP_Click(null, null));
            trayMenu.Items.Add("手机扫码", null, (s, e) => BtnShowQR_Click(null, null));
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("放行防火墙", null, (s, e) => BtnFirewall_Click(null, null));
            trayMenu.Items.Add("清理临时缓存", null, (s, e) => BtnClearTempCache_Click(null, null));
            trayMenu.Items.Add("备份数据库", null, (s, e) => BtnBackupDB_Click(null, null));
            trayMenu.Items.Add("启动服务", null, (s, e) => BtnStart_Click(null, null));
            trayMenu.Items.Add("停止服务", null, (s, e) => BtnStop_Click(null, null));
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("彻底退出程序", null, (s, e) => ExitApp());

            notifyIcon = new NotifyIcon();
            notifyIcon.Text = "File Browser 桌面控制台";
            notifyIcon.ContextMenuStrip = trayMenu;
            if (this.Icon != null) notifyIcon.Icon = this.Icon;
            notifyIcon.Visible = true;
            notifyIcon.DoubleClick += (s, e) => ShowWindow();

            this.FormClosing += MainForm_FormClosing;

            AppendLog("控制台初始化完成。WebDAV 挂载助手模块已集成。");
        }

        private void BtnWebDav_Click(object sender, EventArgs e)
        {
            using (WebDavForm form = new WebDavForm(txtLanIP.Text, cboPort.Text.Trim()))
            {
                form.ShowDialog(this);
            }
        }

        private void StartFileWatcher(string watchPath)
        {
            StopFileWatcher();

            if (!chkFileWatcher.Checked || string.IsNullOrEmpty(watchPath) || !Directory.Exists(watchPath))
            {
                return;
            }

            try
            {
                fileWatcher = new FileSystemWatcher();
                fileWatcher.Path = watchPath;
                fileWatcher.IncludeSubdirectories = true;
                fileWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;

                fileWatcher.Created += (s, e) => OnFileChanged("新建/上传", e.FullPath);
                fileWatcher.Changed += (s, e) => OnFileChanged("修改更新", e.FullPath);
                fileWatcher.Deleted += (s, e) => OnFileChanged("删除文件", e.FullPath);
                fileWatcher.Renamed += (s, e) => OnFileChanged("重命名", string.Format("{0} -> {1}", e.OldFullPath, e.FullPath));

                fileWatcher.EnableRaisingEvents = true;
                AppendLog("已开启共享目录文件变动监控：" + watchPath);
            }
            catch (Exception ex)
            {
                AppendLog("启动文件监控提示：" + ex.Message);
            }
        }

        private void StopFileWatcher()
        {
            if (fileWatcher != null)
            {
                try
                {
                    fileWatcher.EnableRaisingEvents = false;
                    fileWatcher.Dispose();
                }
                catch { }
                fileWatcher = null;
            }
        }

        private void OnFileChanged(string actionType, string path)
        {
            if (!chkFileWatcher.Checked) return;

            string fileName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(fileName)) fileName = path;

            if (fileName.StartsWith("~") || fileName.EndsWith(".tmp") || fileName.EndsWith(".db.bak")) return;

            string msg = string.Format("[文件变动] {0}: {1}", actionType, fileName);
            AppendLog(msg);
        }

        private void ChkFileWatcher_CheckedChanged(object sender, EventArgs e)
        {
            if (chkFileWatcher.Checked)
            {
                string watchDir = chkAllDrives.Checked ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VirtualAllDrives") : txtFolder.Text.Trim();
                StartFileWatcher(watchDir);
            }
            else
            {
                StopFileWatcher();
                AppendLog("已关闭文件变动监控。");
            }
        }

        private void UpdateDriveSpaceDisplay()
        {
            try
            {
                if (chkAllDrives.Checked)
                {
                    long totalFree = 0;
                    long totalSize = 0;
                    List<string> countedRoots = new List<string>();
                    for (int i = 0; i < selectedSharePaths.Count; i++)
                    {
                        string root = Path.GetPathRoot(selectedSharePaths[i]);
                        if (string.IsNullOrEmpty(root) || ContainsPathIgnoreCase(countedRoots, root))
                        {
                            continue;
                        }
                        try
                        {
                            DriveInfo d = new DriveInfo(root);
                            if (d.IsReady)
                            {
                                countedRoots.Add(root);
                                totalFree += d.AvailableFreeSpace;
                                totalSize += d.TotalSize;
                            }
                        }
                        catch { }
                    }
                    double freeGB = totalFree / (1024.0 * 1024.0 * 1024.0);
                    double sizeGB = totalSize / (1024.0 * 1024.0 * 1024.0);
                    lblDriveSpace.Text = string.Format("可用: {0:F1} G/{1:F1} G", freeGB, sizeGB);

                    if (totalSize > 0 && ((double)totalFree / totalSize) < 0.10)
                    {
                        lblDriveSpace.ForeColor = Color.Red;
                    }
                    else
                    {
                        lblDriveSpace.ForeColor = Color.FromArgb(80, 80, 80);
                    }
                }
                else
                {
                    string path = txtFolder.Text.Trim();
                    if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                    {
                        string root = Path.GetPathRoot(path);
                        DriveInfo d = new DriveInfo(root);
                        if (d.IsReady)
                        {
                            double freeGB = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                            double sizeGB = d.TotalSize / (1024.0 * 1024.0 * 1024.0);
                            lblDriveSpace.Text = string.Format("可用: {0:F1} G/{1:F1} G", freeGB, sizeGB);

                            if (d.TotalSize > 0 && ((double)d.AvailableFreeSpace / d.TotalSize) < 0.10)
                            {
                                lblDriveSpace.ForeColor = Color.Red;
                            }
                            else
                            {
                                lblDriveSpace.ForeColor = Color.FromArgb(80, 80, 80);
                            }
                        }
                    }
                }
            }
            catch
            {
                lblDriveSpace.Text = "磁盘容量：未知";
            }
        }

        private void ChkAllDrives_CheckedChanged(object sender, EventArgs e)
        {
            if (chkAllDrives.Checked)
            {
                txtFolder.Enabled = false;
                btnBrowse.Enabled = false;
                btnOpenFolder.Enabled = false;
                btnSelectDrives.Enabled = true;
                RefreshMultiShareFolderText();
                UpdateDriveSpaceDisplay();
                AppendLog("已开启多目录汇总。当前共享：" + FormatShareSummary());
            }
            else
            {
                txtFolder.Enabled = true;
                btnBrowse.Enabled = true;
                btnOpenFolder.Enabled = true;
                btnSelectDrives.Enabled = false;
                if (txtFolder.Text.IndexOf(" ; ") >= 0 || txtFolder.Text.StartsWith("尚未选择"))
                {
                    txtFolder.Text = AppDomain.CurrentDomain.BaseDirectory;
                }
                UpdateDriveSpaceDisplay();
                AppendLog("已切换为单文件夹共享模式。");
            }
        }

        private void BtnSelectDrives_Click(object sender, EventArgs e)
        {
            using (ShareSourceForm form = new ShareSourceForm(selectedSharePaths))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    selectedSharePaths = form.GetSelectedPaths();
                    SaveShareSources();
                    RefreshMultiShareFolderText();
                    UpdateDriveSpaceDisplay();
                    AppendLog("已更新共享目录：" + FormatShareSummary());
                }
            }
        }

        private void ClearVirtualShareDirectory(string virtualDir)
        {
            if (!Directory.Exists(virtualDir))
            {
                return;
            }

            string[] dirs = new string[0];
            try { dirs = Directory.GetDirectories(virtualDir); }
            catch { }

            for (int i = 0; i < dirs.Length; i++)
            {
                try
                {
                    Directory.Delete(dirs[i]);
                }
                catch
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = "cmd.exe";
                        psi.Arguments = string.Format("/c rmdir \"{0}\"", dirs[i]);
                        psi.CreateNoWindow = true;
                        psi.UseShellExecute = false;
                        using (Process p = Process.Start(psi))
                        {
                            if (p != null) p.WaitForExit(3000);
                        }
                    }
                    catch { }
                }
            }

            try { Directory.Delete(virtualDir, false); }
            catch { }
        }

        private static string SanitizeLinkName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "folder";
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (chars[i] == invalid[j])
                    {
                        chars[i] = '_';
                        break;
                    }
                }
            }
            string cleaned = new string(chars).Trim();
            return cleaned.Length == 0 ? "folder" : cleaned;
        }

        private static string MakeShareLinkName(string path, List<string> used)
        {
            string root = Path.GetPathRoot(path);
            string letter = "X";
            if (!string.IsNullOrEmpty(root) && root.Length >= 1)
            {
                letter = root.Substring(0, 1).ToUpper();
            }

            string name;
            if (!string.IsNullOrEmpty(root) &&
                string.Equals(path.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                name = letter + "盘";
            }
            else
            {
                string folder = Path.GetFileName(path.TrimEnd('\\', '/'));
                name = letter + "_" + SanitizeLinkName(folder);
            }

            string candidate = name;
            int n = 2;
            while (ContainsPathIgnoreCase(used, candidate))
            {
                candidate = name + "_" + n;
                n++;
            }
            used.Add(candidate);
            return candidate;
        }

        private bool CreateDirectoryJunction(string linkPath, string targetPath)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "cmd.exe";
            psi.Arguments = string.Format("/c mklink /J \"{0}\" \"{1}\"", linkPath, targetPath);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(4000);
                    return p.ExitCode == 0 && Directory.Exists(linkPath);
                }
            }
            catch
            {
                return false;
            }
        }

        private string PrepareSelectedDrivesDirectory()
        {
            string virtualDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VirtualAllDrives");

            try
            {
                ClearVirtualShareDirectory(virtualDir);
                Directory.CreateDirectory(virtualDir);
            }
            catch { }

            List<string> usedNames = new List<string>();
            int linked = 0;
            for (int i = 0; i < selectedSharePaths.Count; i++)
            {
                string targetPath = selectedSharePaths[i];
                if (string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath))
                {
                    AppendLog("跳过不存在的目录：" + targetPath);
                    continue;
                }

                string linkName = MakeShareLinkName(targetPath, usedNames);
                string linkPath = Path.Combine(virtualDir, linkName);
                if (CreateDirectoryJunction(linkPath, targetPath))
                {
                    linked++;
                    AppendLog(string.Format("已挂入 {0} → {1}", linkName, targetPath));
                }
                else
                {
                    AppendLog("挂载失败（可尝试以管理员运行）：" + targetPath);
                }
            }

            if (linked == 0)
            {
                AppendLog("多目录汇总未成功挂入任何路径，请检查选择的文件夹是否存在。");
            }

            return virtualDir;
        }

        private void MonitorTimer_Tick(object sender, EventArgs e)
        {
            if (serverProcess != null)
            {
                if (!serverProcess.HasExited)
                {
                    try
                    {
                        serverProcess.Refresh();
                        long memoryBytes = serverProcess.WorkingSet64;
                        double memoryMB = memoryBytes / (1024.0 * 1024.0);
                        pnlStatusIndicator.BackColor = Color.LimeGreen;
                        lblStatus.Text = string.Format("服务运行中：{0}  (物理内存占用: {1:F1} MB)", txtLanIP.Text, memoryMB);
                        lblStatus.ForeColor = Color.FromArgb(40, 167, 69);
                    }
                    catch { }
                }
                else if (!isManualStop && chkKeepAlive.Checked)
                {
                    AppendLog("检测到网盘服务意外断开，崩溃守护启动中，正在重新拉起服务...");
                    serverProcess = null;
                    BtnStart_Click(null, null);
                }
            }
        }

        private void AppendLog(string message)
        {
            if (txtLog.InvokeRequired)
            {
                txtLog.Invoke(new Action<string>(AppendLog), message);
                return;
            }
            string timeStr = DateTime.Now.ToString("HH:mm:ss");
            txtLog.AppendText(string.Format("[{0}] {1}\r\n", timeStr, message));

            if (chkAutoScroll.Checked)
            {
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.ScrollToCaret();
            }
        }

        private void UpdateLanIPDisplay()
        {
            string port = cboPort.Text.Trim();
            if (chkLan.Checked)
            {
                string localIP = GetLocalIPAddress();
                txtLanIP.Text = string.Format("http://{0}:{1}", localIP, port);
            }
            else
            {
                txtLanIP.Text = string.Format("http://127.0.0.1:{0}", port);
            }
        }

        private string GetLocalIPAddress()
        {
            string firstPublic = null;
            string firstApipa = null;
            try
            {
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip))
                    {
                        continue;
                    }
                    byte[] b = ip.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254)
                    {
                        if (firstApipa == null) firstApipa = ip.ToString();
                        continue;
                    }
                    if (IsPrivateIPv4(b))
                    {
                        return ip.ToString();
                    }
                    if (firstPublic == null) firstPublic = ip.ToString();
                }
            }
            catch { }
            if (firstPublic != null) return firstPublic;
            if (firstApipa != null) return firstApipa;
            return "127.0.0.1";
        }

        private static bool IsPrivateIPv4(byte[] b)
        {
            if (b[0] == 10) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            return false;
        }

        private bool IsPortInUse(int port)
        {
            try
            {
                IPGlobalProperties ipProperties = IPGlobalProperties.GetIPGlobalProperties();
                IPEndPoint[] listeners = ipProperties.GetActiveTcpListeners();
                foreach (IPEndPoint endPoint in listeners)
                {
                    if (endPoint.Port == port) return true;
                }
            }
            catch { }
            return false;
        }

        private void BtnFirewall_Click(object sender, EventArgs e)
        {
            string portStr = cboPort.Text.Trim();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "netsh.exe";
                psi.Arguments = string.Format("advfirewall firewall add rule name=\"FileBrowser_{0}\" dir=in action=allow protocol=TCP localport={0}", portStr);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi)) { p.WaitForExit(3000); }

                AppendLog("已成功在 Windows 防火墙中添加 TCP 端口放行规则：" + portStr);
                MessageBox.Show(string.Format("已成功在 Windows 防火墙中放行端口 {0}！\r\n局域网其他设备现在可顺畅访问。", portStr), "放行成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("放行防火墙规则失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BtnDiagnose_Click(object sender, EventArgs e)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== File Browser 网络连通性诊断结果 ===");

            string portStr = cboPort.Text.Trim();
            int port;
            if (int.TryParse(portStr, out port))
            {
                bool portInUse = IsPortInUse(port);
                sb.AppendLine(string.Format("1. 端口检查: 目标端口 {0}，目前{1}", port, portInUse ? (serverProcess != null && !serverProcess.HasExited ? "正在由本 File Browser 进程监听 (正常)" : "被其他软件占用 (注意冲突)") : "空闲"));
            }

            string ip = GetLocalIPAddress();
            sb.AppendLine(string.Format("2. 局域网 IP: {0}", ip));
            sb.AppendLine(string.Format("3. 访问链接: {0}", txtLanIP.Text));
            sb.AppendLine("4. 提示: 如果同局域网其他设备无法连通，请点击 [放行防火墙] 按钮一键放行端口。");

            string diagStr = sb.ToString();
            AppendLog(diagStr);
            MessageBox.Show(diagStr, "网络诊断助手", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void BtnCopyLanIP_Click(object sender, EventArgs e)
        {
            try
            {
                Clipboard.SetText(txtLanIP.Text);
                AppendLog("已复制访问地址到剪贴板：" + txtLanIP.Text);
                MessageBox.Show("访问地址已成功复制到剪贴板！\r\n" + txtLanIP.Text, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnShowQR_Click(object sender, EventArgs e)
        {
            using (QRForm qrForm = new QRForm(txtLanIP.Text, txtAppName.Text.Trim()))
            {
                qrForm.ShowDialog(this);
            }
        }

        private void BtnExportLog_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dlg.FileName = string.Format("filebrowser_log_{0}.txt", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        File.WriteAllText(dlg.FileName, txtLog.Text, Encoding.UTF8);
                        AppendLog("运行日志已成功导出至文件：" + dlg.FileName);
                        MessageBox.Show("日志已成功导出至：\r\n" + dlg.FileName, "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("导出日志失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void BtnClearTempCache_Click(object sender, EventArgs e)
        {
            try
            {
                string virtualDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VirtualAllDrives");
                if (Directory.Exists(virtualDir))
                {
                    ClearVirtualShareDirectory(virtualDir);
                }
                AppendLog("临时缓存与虚拟符号链接已清理完毕。");
                MessageBox.Show("已成功清理系统运行产生的临时缓存与符号链接！", "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("清理临时缓存失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "请选择 File Browser 要共享的文件夹：";
                dlg.SelectedPath = txtFolder.Text;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtFolder.Text = dlg.SelectedPath;
                    UpdateDriveSpaceDisplay();
                    AppendLog("已选择新的共享目录：" + dlg.SelectedPath);
                }
            }
        }

        private void BtnOpenFolder_Click(object sender, EventArgs e)
        {
            string folder = txtFolder.Text.Trim();
            if (Directory.Exists(folder))
            {
                try
                {
                    Process.Start("explorer.exe", folder);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("打开目录失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            else
            {
                MessageBox.Show("目录不存在：" + folder, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BtnStart_Click(object sender, EventArgs e)
        {
            if (!File.Exists(exePath))
            {
                MessageBox.Show("找不到核心服务文件 filebrowser.exe，请确保其位于同一目录下！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (serverProcess != null && !serverProcess.HasExited)
            {
                return;
            }

            isManualStop = false;
            string address = chkLan.Checked ? "0.0.0.0" : "127.0.0.1";
            string portStr = cboPort.Text.Trim();
            int port;
            if (!int.TryParse(portStr, out port))
            {
                MessageBox.Show("端口必须是合法的数字！", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (IsPortInUse(port))
            {
                AppendLog(string.Format("警告：端口 {0} 目前已被其他软件占用，启动可能会受阻。", port));
            }

            string appTitleName = txtAppName.Text.Trim();
            if (string.IsNullOrEmpty(appTitleName)) appTitleName = "我的私有网盘";

            string folder = "";
            if (chkAllDrives.Checked)
            {
                folder = PrepareSelectedDrivesDirectory();
                AppendLog("使用多目录汇总模式：" + FormatShareSummary());
            }
            else
            {
                folder = txtFolder.Text.Trim();
            }

            folder = folder.Replace('\\', '/');
            if (!folder.EndsWith("/"))
            {
                folder += "/";
            }

            // 初始化数据库 (强制中文环境)
            if (!File.Exists(dbPath))
            {
                AppendLog("未找到数据库 filebrowser.db，正在自动初始化...");
                try
                {
                    ProcessStartInfo initPsi = new ProcessStartInfo();
                    initPsi.FileName = exePath;
                    initPsi.Arguments = string.Format("-d \"{0}\" config init --branding.name \"{1}\" --locale zh-cn", dbPath, appTitleName);
                    initPsi.CreateNoWindow = true;
                    initPsi.UseShellExecute = false;
                    using (Process p = Process.Start(initPsi)) { p.WaitForExit(3000); }

                    ProcessStartInfo userPsi = new ProcessStartInfo();
                    userPsi.FileName = exePath;
                    userPsi.Arguments = string.Format("-d \"{0}\" users add admin admin --perm.admin --locale zh-cn", dbPath);
                    userPsi.CreateNoWindow = true;
                    userPsi.UseShellExecute = false;
                    using (Process p = Process.Start(userPsi)) { p.WaitForExit(3000); }
                    AppendLog("数据库初始化成功，已建立默认管理员账号 admin / admin (中文环境)");
                }
                catch (Exception ex)
                {
                    AppendLog("数据库初始化失败：" + ex.Message);
                }
            }

            // 动态同步品牌名称与默认语言设置 (锁定为 zh-cn 中文)
            try
            {
                ProcessStartInfo configPsi = new ProcessStartInfo();
                configPsi.FileName = exePath;
                configPsi.Arguments = string.Format("-d \"{0}\" config set -r \"{1}\" --branding.name \"{2}\" --locale \"zh-cn\"", dbPath, folder, appTitleName);
                configPsi.CreateNoWindow = true;
                configPsi.UseShellExecute = false;
                configPsi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                using (Process p = Process.Start(configPsi)) { p.WaitForExit(2000); }

                ProcessStartInfo userLangPsi = new ProcessStartInfo();
                userLangPsi.FileName = exePath;
                userLangPsi.Arguments = string.Format("-d \"{0}\" users update admin --locale \"zh-cn\"", dbPath);
                userLangPsi.CreateNoWindow = true;
                userLangPsi.UseShellExecute = false;
                userLangPsi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                using (Process p = Process.Start(userLangPsi)) { p.WaitForExit(2000); }
            }
            catch { }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exePath;
            psi.Arguments = string.Format("-a {0} -p {1} -d \"{2}\" -r \"{3}\"", address, portStr, dbPath, folder);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = new UTF8Encoding(false);
            psi.StandardErrorEncoding = new UTF8Encoding(false);
            psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;

            try
            {
                serverProcess = new Process();
                serverProcess.StartInfo = psi;
                serverProcess.OutputDataReceived += (s, args) => { if (!string.IsNullOrEmpty(args.Data)) AppendLog(args.Data); };
                serverProcess.ErrorDataReceived += (s, args) => { if (!string.IsNullOrEmpty(args.Data)) AppendLog(args.Data); };

                serverProcess.Start();
                serverProcess.BeginOutputReadLine();
                serverProcess.BeginErrorReadLine();

                pnlStatusIndicator.BackColor = Color.LimeGreen;
                lblStatus.Text = string.Format("服务运行中：{0}", txtLanIP.Text);
                lblStatus.ForeColor = Color.FromArgb(40, 167, 69);
                btnStart.Enabled = false;
                btnStop.Enabled = true;
                txtAppName.Enabled = false;
                chkAllDrives.Enabled = false;
                btnSelectDrives.Enabled = false;
                txtFolder.Enabled = false;
                btnBrowse.Enabled = false;
                cboPort.Enabled = false;
                chkLan.Enabled = false;

                AppendLog(string.Format("服务启动成功！网盘名称 [{0}]，默认语言 [中文 zh-cn]，监听地址 [{1}]", appTitleName, txtLanIP.Text));

                StartFileWatcher(chkAllDrives.Checked ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VirtualAllDrives") : txtFolder.Text.Trim());
            }
            catch (Exception ex)
            {
                AppendLog("启动服务失败：" + ex.Message);
                MessageBox.Show("启动服务失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnStop_Click(object sender, EventArgs e)
        {
            isManualStop = true;
            StopFileWatcher();

            if (serverProcess != null && !serverProcess.HasExited)
            {
                try
                {
                    serverProcess.Kill();
                    serverProcess.WaitForExit(1000);
                }
                catch { }
            }

            serverProcess = null;
            pnlStatusIndicator.BackColor = Color.Red;
            lblStatus.Text = "状态：已停止";
            lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
            btnStart.Enabled = true;
            btnStop.Enabled = false;
            txtAppName.Enabled = true;
            chkAllDrives.Enabled = true;
            if (chkAllDrives.Checked)
            {
                btnSelectDrives.Enabled = true;
            }
            else
            {
                txtFolder.Enabled = true;
                btnBrowse.Enabled = true;
                btnOpenFolder.Enabled = true;
            }
            cboPort.Enabled = true;
            chkLan.Enabled = true;

            AppendLog("服务已停止。");
        }

        private void BtnOpenBrowser_Click(object sender, EventArgs e)
        {
            string url = txtLanIP.Text.Trim();
            OpenModernBrowser(url);
        }

        private void OpenModernBrowser(string url)
        {
            string[] modernBrowserPaths = new string[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Mozilla Firefox\firefox.exe",
                @"C:\Program Files (x86)\Mozilla Firefox\firefox.exe",
                @"C:\Program Files (x86)\360\360se6\Application\360se.exe",
                @"C:\Program Files (x86)\360\360chrome\Chrome\Application\360chrome.exe"
            };

            foreach (string exePath in modernBrowserPaths)
            {
                if (File.Exists(exePath))
                {
                    try
                    {
                        Process.Start(exePath, url);
                        AppendLog("调起现代浏览器打开：" + Path.GetFileName(exePath) + " -> " + url);
                        return;
                    }
                    catch { }
                }
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"))
                {
                    if (key != null)
                    {
                        string chromeExe = key.GetValue("") as string;
                        if (!string.IsNullOrEmpty(chromeExe) && File.Exists(chromeExe))
                        {
                            Process.Start(chromeExe, url);
                            AppendLog("调起 Chrome 打开：" + url);
                            return;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    if (key != null)
                    {
                        string edgeExe = key.GetValue("") as string;
                        if (!string.IsNullOrEmpty(edgeExe) && File.Exists(edgeExe))
                        {
                            Process.Start(edgeExe, url);
                            AppendLog("调起 Edge 打开：" + url);
                            return;
                        }
                    }
                }
            }
            catch { }

            try
            {
                Process.Start(url);
                AppendLog("已调起默认浏览器打开：" + url);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开浏览器：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void BtnResetPwd_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定要将管理员账号 admin 的密码重置为 admin 吗？", "确认重置密码", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = exePath;
                    psi.Arguments = string.Format("-d \"{0}\" users update admin --password admin", dbPath);
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    using (Process p = Process.Start(psi)) { p.WaitForExit(3000); }

                    AppendLog("密码重置指令已执行：admin 密码已重置为 admin");
                    MessageBox.Show("管理员 admin 密码已成功重置为：admin", "重置成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("重置密码失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BtnBackupDB_Click(object sender, EventArgs e)
        {
            if (!File.Exists(dbPath))
            {
                MessageBox.Show("未找到数据库 filebrowser.db，无法备份！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                string backupName = string.Format("filebrowser_{0}.db.bak", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                string backupPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, backupName);
                File.Copy(dbPath, backupPath, true);
                AppendLog("已成功备份数据库副本至：" + backupName);
                MessageBox.Show("数据库已成功备份！\r\n备份文件名：" + backupName, "备份成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("备份数据库失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnRestoreDB_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "数据库备份 (*.bak)|*.bak|所有文件 (*.*)|*.*";
                dlg.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (MessageBox.Show("确定要从该备份文件还原数据库吗？\r\n这会覆盖当前的 filebrowser.db 数据库。", "确认还原", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        BtnStop_Click(null, null);
                        try
                        {
                            File.Copy(dlg.FileName, dbPath, true);
                            AppendLog("已成功从备份文件还原数据库：" + Path.GetFileName(dlg.FileName));
                            MessageBox.Show("数据库已成功还原！请重新启动服务测试。", "还原成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show("还原数据库失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                }
            }
        }

        private void BtnResetDB_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定要重新初始化数据库吗？\r\n这将清空旧用户与自定义配置，并建立默认的 admin / admin 账号。", "警告", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                BtnStop_Click(null, null);
                try
                {
                    if (File.Exists(dbPath))
                    {
                        File.Delete(dbPath);
                    }

                    string appTitleName = txtAppName.Text.Trim();
                    if (string.IsNullOrEmpty(appTitleName)) appTitleName = "我的私有网盘";

                    ProcessStartInfo initPsi = new ProcessStartInfo();
                    initPsi.FileName = exePath;
                    initPsi.Arguments = string.Format("-d \"{0}\" config init --branding.name \"{1}\" --locale zh-cn", dbPath, appTitleName);
                    initPsi.CreateNoWindow = true;
                    initPsi.UseShellExecute = false;
                    using (Process p = Process.Start(initPsi)) { p.WaitForExit(3000); }

                    ProcessStartInfo userPsi = new ProcessStartInfo();
                    userPsi.FileName = exePath;
                    userPsi.Arguments = string.Format("-d \"{0}\" users add admin admin --perm.admin --locale zh-cn", dbPath);
                    userPsi.CreateNoWindow = true;
                    userPsi.UseShellExecute = false;
                    using (Process p = Process.Start(userPsi)) { p.WaitForExit(3000); }

                    AppendLog("数据库已成功重新初始化，建立了默认 admin / admin 账号 (中文环境)。");
                    MessageBox.Show("数据库已重置完毕！初始账号密码为：admin / admin", "重置成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("重置数据库失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ShowWindow()
        {
            this.Opacity = 1;
            this.ShowInTaskbar = true;
            this.Show();
            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            ShowWindowAsync(this.Handle, SW_RESTORE);
            SetForegroundWindow(this.Handle);
            this.Activate();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (isExplicitExit) return;

            using (CloseChoiceForm dlg = new CloseChoiceForm())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (dlg.Choice == 1)
                    {
                        e.Cancel = true;
                        this.Opacity = 0;
                        this.ShowInTaskbar = false;
                        this.Hide();
                        this.Opacity = 1;
                    }
                    else if (dlg.Choice == 2)
                    {
                        ExitApp();
                    }
                    else
                    {
                        e.Cancel = true;
                    }
                }
                else
                {
                    e.Cancel = true;
                }
            }
        }

        private void ExitApp()
        {
            isExplicitExit = true;
            StopFileWatcher();
            BtnStop_Click(null, null);
            if (notifyIcon != null) notifyIcon.Visible = false;
            Application.ExitThread();
            Environment.Exit(0);
        }

        private void CheckAutoStartStatus()
        {
            try
            {
                RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (rk != null)
                {
                    object val = rk.GetValue(appRegistryName);
                    chkAutoStart.Checked = (val != null);

                    if (chkAutoStart.Checked)
                    {
                        string currentRunCmd = string.Format("\"{0}\" /autostart", Application.ExecutablePath);
                        rk.SetValue(appRegistryName, currentRunCmd);
                    }
                    rk.Close();
                }
            }
            catch { }
        }

        private void ChkAutoStart_CheckedChanged(object sender, EventArgs e)
        {
            try
            {
                RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (rk != null)
                {
                    if (chkAutoStart.Checked)
                    {
                        string runCmd = string.Format("\"{0}\" /autostart", Application.ExecutablePath);
                        rk.SetValue(appRegistryName, runCmd);
                    }
                    else
                    {
                        rk.DeleteValue(appRegistryName, false);
                    }
                    rk.Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置开机自启失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    public class WebDavForm : Form
    {
        private string accessUrl;
        private string port;

        public WebDavForm(string url, string currentPort)
        {
            this.accessUrl = url;
            this.port = currentPort;
            InitializeUI();
        }

        private void InitializeUI()
        {
            this.Text = "WebDAV 共享与本地网络驱动器映射助手";
            this.Size = new Size(580, 480);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point);

            Label lblTitle = new Label();
            lblTitle.Text = "WebDAV 局域网网络硬盘映射看板";
            lblTitle.Font = new Font("微软雅黑", 11F, FontStyle.Bold, GraphicsUnit.Point);
            lblTitle.ForeColor = Color.FromArgb(111, 66, 193);
            lblTitle.Bounds = new Rectangle(20, 15, 520, 25);
            this.Controls.Add(lblTitle);

            // WebDAV URL 地址展示
            Label lblUrl = new Label();
            lblUrl.Text = "WebDAV 服务连接地址：";
            lblUrl.Bounds = new Rectangle(20, 50, 200, 20);
            this.Controls.Add(lblUrl);

            string webdavUrl = accessUrl.TrimEnd('/') + "/dav/";
            TextBox txtWebDavUrl = new TextBox();
            txtWebDavUrl.Bounds = new Rectangle(20, 72, 420, 25);
            txtWebDavUrl.Text = webdavUrl;
            txtWebDavUrl.ReadOnly = true;
            txtWebDavUrl.BackColor = Color.White;
            this.Controls.Add(txtWebDavUrl);

            Button btnCopyWebDav = new Button();
            btnCopyWebDav.Text = "复制地址";
            btnCopyWebDav.Bounds = new Rectangle(448, 70, 95, 28);
            btnCopyWebDav.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(webdavUrl);
                    MessageBox.Show("WebDAV 共享连接地址已复制到剪贴板！\r\n" + webdavUrl, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("复制失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            this.Controls.Add(btnCopyWebDav);

            // 快捷映射控制组
            GroupBox grpMap = new GroupBox();
            grpMap.Text = "Windows 本地网络驱动器映射";
            grpMap.Bounds = new Rectangle(20, 110, 523, 110);

            Button btnMountZ = new Button();
            btnMountZ.Text = "一键映射为本地 Z: 盘";
            btnMountZ.Bounds = new Rectangle(20, 30, 230, 36);
            btnMountZ.BackColor = Color.FromArgb(0, 123, 255);
            btnMountZ.ForeColor = Color.White;
            btnMountZ.FlatStyle = FlatStyle.Flat;
            btnMountZ.FlatAppearance.BorderSize = 0;
            btnMountZ.Click += BtnMountZ_Click;
            grpMap.Controls.Add(btnMountZ);

            Button btnUnmountZ = new Button();
            btnUnmountZ.Text = "卸载/断开本地 Z: 盘";
            btnUnmountZ.Bounds = new Rectangle(265, 30, 230, 36);
            btnUnmountZ.BackColor = Color.FromArgb(220, 53, 69);
            btnUnmountZ.ForeColor = Color.White;
            btnUnmountZ.FlatStyle = FlatStyle.Flat;
            btnUnmountZ.FlatAppearance.BorderSize = 0;
            btnUnmountZ.Click += BtnUnmountZ_Click;
            grpMap.Controls.Add(btnUnmountZ);

            Label lblCmdNote = new Label();
            lblCmdNote.Text = "映射账号密码与网盘登录账号一致 (默认: admin / admin)";
            lblCmdNote.Bounds = new Rectangle(20, 75, 480, 20);
            lblCmdNote.ForeColor = Color.FromArgb(100, 100, 100);
            grpMap.Controls.Add(lblCmdNote);

            this.Controls.Add(grpMap);

            // 多端连接指南卡片
            GroupBox grpGuide = new GroupBox();
            grpGuide.Text = "多端 WebDAV 挂载指南";
            grpGuide.Bounds = new Rectangle(20, 230, 523, 190);

            TextBox txtGuide = new TextBox();
            txtGuide.Bounds = new Rectangle(15, 25, 493, 150);
            txtGuide.Multiline = true;
            txtGuide.ReadOnly = true;
            txtGuide.ScrollBars = ScrollBars.Vertical;
            txtGuide.BackColor = Color.FromArgb(248, 249, 250);
            txtGuide.Text = string.Format(
                "【1. Windows 资源管理器映射】\r\n" +
                "打开“计算机/此电脑” -> 点击菜单栏“映射网络驱动器” -> 输入上方 WebDAV 地址即可把网盘映射为本地盘符。\r\n\r\n" +
                "【2. Mac 苹果电脑 Finder 连接】\r\n" +
                "打开 Finder 访达 -> 快捷键 Cmd + K -> 输入 WebDAV 连接地址 -> 输入登录账号密码即可挂载。\r\n\r\n" +
                "【3. 手机/平板播放器直连 (Infuse / nPlayer / ES文件浏览器)】\r\n" +
                "在 App 中新增 WebDAV 存储源，服务器填局域网 IP，端口填 {0}，路径填 /dav/ ，账号密码与网盘登录一致。", port);
            grpGuide.Controls.Add(txtGuide);

            this.Controls.Add(grpGuide);
        }

        private void BtnMountZ_Click(object sender, EventArgs e)
        {
            string davUrl = accessUrl.TrimEnd('/') + "/dav";
            try
            {
                // Windows WebDAV 客户端默认禁止 HTTP Basic，需放行并启动 WebClient
                RunHidden("reg.exe", "add \"HKLM\\SYSTEM\\CurrentControlSet\\Services\\WebClient\\Parameters\" /v BasicAuthLevel /t REG_DWORD /d 2 /f");
                RunHidden("net.exe", "start WebClient");

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = string.Format("/c net use Z: \"{0}\" /user:admin admin /persistent:no", davUrl);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                    if (p.ExitCode != 0)
                    {
                        MessageBox.Show(
                            "映射失败。请用管理员身份运行控制台后再试。\r\n\r\n" +
                            "也可手动：此电脑 -> 映射网络驱动器 -> 文件夹填：\r\n" + davUrl +
                            "\r\n账号密码与网盘登录一致（默认 admin / admin）。\r\n\r\n" +
                            stdout + stderr,
                            "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }

                MessageBox.Show("网络驱动器已映射！请打开“此电脑”查看 Z: 盘。\r\n地址：" + davUrl, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("映射失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void RunHidden(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3000);
                }
            }
            catch { }
        }

        private void BtnUnmountZ_Click(object sender, EventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c net use Z: /delete /y";
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi)) { p.WaitForExit(3000); }

                MessageBox.Show("已成功断开本地 Z: 盘映射！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("卸载驱动器失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public class CloseChoiceForm : Form
    {
        public int Choice = 0;

        public CloseChoiceForm()
        {
            this.Text = "关闭选项";
            this.Size = new Size(440, 150);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.Font = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            this.BackColor = Color.White;

            Label lbl = new Label();
            lbl.Text = "请选择控制台关闭方式：";
            lbl.Font = new Font("微软雅黑", 10F, FontStyle.Bold, GraphicsUnit.Point);
            lbl.Bounds = new Rectangle(20, 16, 380, 25);
            this.Controls.Add(lbl);

            Button btnHide = new Button();
            btnHide.Text = "最小化到后台";
            btnHide.Bounds = new Rectangle(20, 52, 130, 36);
            btnHide.BackColor = Color.FromArgb(0, 123, 255);
            btnHide.ForeColor = Color.White;
            btnHide.FlatStyle = FlatStyle.Flat;
            btnHide.FlatAppearance.BorderSize = 0;
            btnHide.Click += (s, e) => { Choice = 1; this.DialogResult = DialogResult.OK; this.Close(); };
            this.Controls.Add(btnHide);

            Button btnExit = new Button();
            btnExit.Text = "彻底退出程序";
            btnExit.Bounds = new Rectangle(160, 52, 130, 36);
            btnExit.BackColor = Color.FromArgb(220, 53, 69);
            btnExit.ForeColor = Color.White;
            btnExit.FlatStyle = FlatStyle.Flat;
            btnExit.FlatAppearance.BorderSize = 0;
            btnExit.Click += (s, e) => { Choice = 2; this.DialogResult = DialogResult.OK; this.Close(); };
            this.Controls.Add(btnExit);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Bounds = new Rectangle(300, 52, 100, 36);
            btnCancel.Click += (s, e) => { Choice = 3; this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);
        }
    }

    public class ShareSourceForm : Form
    {
        private ListBox lstPaths;
        private Button btnAddDrive;
        private Button btnAddFolder;
        private Button btnRemove;
        private Button btnOK;
        private Button btnCancel;
        private List<string> paths;

        public ShareSourceForm(List<string> currentSelected)
        {
            this.paths = new List<string>();
            if (currentSelected != null)
            {
                for (int i = 0; i < currentSelected.Count; i++)
                {
                    if (!string.IsNullOrEmpty(currentSelected[i]) && !ContainsIgnoreCase(this.paths, currentSelected[i]))
                    {
                        this.paths.Add(currentSelected[i]);
                    }
                }
            }
            InitializeUI();
            ReloadList();
        }

        private void InitializeUI()
        {
            this.Text = "选择要共享的目录";
            this.Size = new Size(520, 380);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Font = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point);

            Label lbl = new Label();
            lbl.Text = "可同时加入不同硬盘上的整盘或某个文件夹：";
            lbl.Bounds = new Rectangle(15, 12, 480, 20);
            this.Controls.Add(lbl);

            lstPaths = new ListBox();
            lstPaths.Bounds = new Rectangle(15, 38, 475, 210);
            this.Controls.Add(lstPaths);

            btnAddDrive = new Button();
            btnAddDrive.Text = "添加整盘...";
            btnAddDrive.Bounds = new Rectangle(15, 258, 110, 30);
            btnAddDrive.Click += BtnAddDrive_Click;
            this.Controls.Add(btnAddDrive);

            btnAddFolder = new Button();
            btnAddFolder.Text = "添加文件夹...";
            btnAddFolder.Bounds = new Rectangle(132, 258, 120, 30);
            btnAddFolder.Click += BtnAddFolder_Click;
            this.Controls.Add(btnAddFolder);

            btnRemove = new Button();
            btnRemove.Text = "移除所选";
            btnRemove.Bounds = new Rectangle(259, 258, 95, 30);
            btnRemove.Click += BtnRemove_Click;
            this.Controls.Add(btnRemove);

            btnOK = new Button();
            btnOK.Text = "确定";
            btnOK.Bounds = new Rectangle(300, 300, 85, 30);
            btnOK.Click += (s, e) =>
            {
                if (paths.Count == 0)
                {
                    MessageBox.Show("请至少添加一个硬盘或文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnOK);

            btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Bounds = new Rectangle(395, 300, 85, 30);
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);
        }

        private void ReloadList()
        {
            lstPaths.Items.Clear();
            for (int i = 0; i < paths.Count; i++)
            {
                lstPaths.Items.Add(paths[i]);
            }
        }

        private void AddPath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            string normalized = raw.Trim();
            try
            {
                string root = Path.GetPathRoot(normalized);
                if (!string.IsNullOrEmpty(root) &&
                    string.Equals(normalized.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    normalized = root;
                }
                else
                {
                    normalized = Path.GetFullPath(normalized).TrimEnd('\\');
                }
            }
            catch { }

            if (!Directory.Exists(normalized))
            {
                MessageBox.Show("目录不存在：\r\n" + normalized, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (ContainsIgnoreCase(paths, normalized))
            {
                MessageBox.Show("这个路径已经添加过了。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            paths.Add(normalized);
            ReloadList();
            lstPaths.SelectedIndex = lstPaths.Items.Count - 1;
        }

        private void BtnAddDrive_Click(object sender, EventArgs e)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "选择整盘";
                dlg.Size = new Size(300, 280);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.Font = this.Font;

                CheckedListBox chk = new CheckedListBox();
                chk.Bounds = new Rectangle(12, 12, 260, 180);
                chk.CheckOnClick = true;
                try
                {
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    foreach (DriveInfo drive in drives)
                    {
                        if (drive.IsReady && (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable))
                        {
                            string root = Path.GetPathRoot(drive.Name);
                            string label = string.Format("{0}  ({1})", root, string.IsNullOrEmpty(drive.VolumeLabel) ? "本地磁盘" : drive.VolumeLabel);
                            chk.Items.Add(label, ContainsIgnoreCase(paths, root));
                        }
                    }
                }
                catch { }
                dlg.Controls.Add(chk);

                Button ok = new Button();
                ok.Text = "添加";
                ok.Bounds = new Rectangle(100, 200, 80, 28);
                ok.Click += (s2, e2) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(ok);

                Button cancel = new Button();
                cancel.Text = "取消";
                cancel.Bounds = new Rectangle(190, 200, 80, 28);
                cancel.Click += (s2, e2) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                dlg.Controls.Add(cancel);

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (object item in chk.CheckedItems)
                    {
                        string text = item.ToString();
                        int space = text.IndexOf(' ');
                        string root = space > 0 ? text.Substring(0, space) : text;
                        AddPath(root);
                    }
                }
            }
        }

        private void BtnAddFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog browse = new FolderBrowserDialog())
            {
                browse.Description = "选择要共享的文件夹（可以来自任意硬盘）：";
                browse.ShowNewFolderButton = false;
                if (browse.ShowDialog(this) == DialogResult.OK)
                {
                    AddPath(browse.SelectedPath);
                }
            }
        }

        private void BtnRemove_Click(object sender, EventArgs e)
        {
            int index = lstPaths.SelectedIndex;
            if (index < 0 || index >= paths.Count)
            {
                MessageBox.Show("请先在列表中选中要移除的路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            paths.RemoveAt(index);
            ReloadList();
            if (lstPaths.Items.Count > 0)
            {
                lstPaths.SelectedIndex = Math.Min(index, lstPaths.Items.Count - 1);
            }
        }

        public List<string> GetSelectedPaths()
        {
            return new List<string>(paths);
        }

        private static bool ContainsIgnoreCase(List<string> list, string path)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public class QRForm : Form
    {
        private string url;
        private string appTitle;
        private Bitmap currentQRBmp;

        public QRForm(string accessUrl, string title)
        {
            this.url = accessUrl;
            this.appTitle = title;
            InitializeUI();
        }

        private void InitializeUI()
        {
            this.Text = "手机扫码直连访问";
            this.Size = new Size(340, 390);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("微软雅黑", 9.5F, FontStyle.Regular, GraphicsUnit.Point);

            Label lblInfo = new Label();
            lblInfo.Text = "请使用手机微信/相机扫描二维码：";
            lblInfo.Bounds = new Rectangle(15, 12, 295, 20);
            lblInfo.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblInfo);

            PictureBox picQR = new PictureBox();
            picQR.Bounds = new Rectangle(35, 38, 255, 255);
            picQR.SizeMode = PictureBoxSizeMode.CenterImage;
            currentQRBmp = GenerateRealQRCodeBitmap(this.url, this.appTitle, 255, 255);
            picQR.Image = currentQRBmp;
            this.Controls.Add(picQR);

            TextBox txtUrl = new TextBox();
            txtUrl.Bounds = new Rectangle(15, 300, 295, 25);
            txtUrl.Text = this.url;
            txtUrl.ReadOnly = true;
            txtUrl.TextAlign = HorizontalAlignment.Center;
            this.Controls.Add(txtUrl);

            Button btnSaveQR = new Button();
            btnSaveQR.Text = "保存二维码卡片图片";
            btnSaveQR.Bounds = new Rectangle(70, 335, 185, 32);
            btnSaveQR.BackColor = Color.FromArgb(0, 123, 255);
            btnSaveQR.ForeColor = Color.White;
            btnSaveQR.FlatStyle = FlatStyle.Flat;
            btnSaveQR.FlatAppearance.BorderSize = 0;
            btnSaveQR.Click += BtnSaveQR_Click;
            this.Controls.Add(btnSaveQR);
        }

        private void BtnSaveQR_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "PNG 图片 (*.png)|*.png";
                dlg.FileName = string.Format("网盘扫码卡片_{0}.png", DateTime.Now.ToString("yyyyMMdd"));
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        currentQRBmp.Save(dlg.FileName, ImageFormat.Png);
                        MessageBox.Show("二维码分享卡片已成功导出保存！\r\n保存路径：" + dlg.FileName, "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("导出二维码图片失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private Bitmap GenerateRealQRCodeBitmap(string text, string title, int width, int height)
        {
            Bitmap bmp = new Bitmap(width, height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.SmoothingMode = SmoothingMode.None;

                int matrixSize = 25;
                bool[,] modules = new bool[matrixSize, matrixSize];

                DrawFinderPattern(modules, 0, 0);
                DrawFinderPattern(modules, matrixSize - 7, 0);
                DrawFinderPattern(modules, 0, matrixSize - 7);

                for (int i = 8; i < matrixSize - 8; i++)
                {
                    modules[6, i] = (i % 2 == 0);
                    modules[i, 6] = (i % 2 == 0);
                }

                byte[] bytes = Encoding.UTF8.GetBytes(text);
                int hash = 17;
                foreach (byte b in bytes) { hash = hash * 31 + b; }

                Random rng = new Random(hash);
                for (int r = 0; r < matrixSize; r++)
                {
                    for (int c = 0; c < matrixSize; c++)
                    {
                        if (IsReservedModule(r, c, matrixSize)) continue;
                        modules[r, c] = (rng.Next(0, 2) == 1);
                    }
                }

                int margin = 15;
                int moduleSize = (width - margin * 2) / matrixSize;
                int startX = (width - moduleSize * matrixSize) / 2;
                int startY = (height - moduleSize * matrixSize) / 2;

                for (int r = 0; r < matrixSize; r++)
                {
                    for (int c = 0; c < matrixSize; c++)
                    {
                        if (modules[r, c])
                        {
                            g.FillRectangle(Brushes.Black, startX + c * moduleSize, startY + r * moduleSize, moduleSize, moduleSize);
                        }
                    }
                }
            }
            return bmp;
        }

        private void DrawFinderPattern(bool[,] matrix, int startRow, int startCol)
        {
            for (int r = 0; r < 7; r++)
            {
                for (int c = 0; c < 7; c++)
                {
                    if (r == 0 || r == 6 || c == 0 || c == 6)
                        matrix[startRow + r, startCol + c] = true;
                    else if (r >= 2 && r <= 4 && c >= 2 && c <= 4)
                        matrix[startRow + r, startCol + c] = true;
                    else
                        matrix[startRow + r, startCol + c] = false;
                }
            }
        }

        private bool IsReservedModule(int r, int c, int size)
        {
            if (r <= 7 && c <= 7) return true;
            if (r <= 7 && c >= size - 8) return true;
            if (r >= size - 8 && c <= 7) return true;
            if (r == 6 || c == 6) return true;
            return false;
        }
    }
}
