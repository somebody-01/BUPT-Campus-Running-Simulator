using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TrackSystem;

namespace BinhaiRun;

internal sealed class PortalSetupDialog : Form
{
	private enum Next { Inspect, Configure, Settings, Restart, Connect, AutoCertificate, Finish }
	private static readonly Color Ink = Color.FromArgb(23, 49, 45);
	private static readonly Color Teal = Color.FromArgb(14, 103, 84);
	private static readonly Color Muted = Color.FromArgb(71, 91, 84);
	private static readonly Color Warning = Color.FromArgb(155, 70, 17);
	private readonly PortalOptions options;
	private readonly bool resumed;
	private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
	private readonly Label[] steps = new Label[3];
	private readonly Label heading = Caption(16, true);
	private readonly Label detail = Caption(10, false);
	private readonly Label endpoint = Caption(9, false);
	private readonly Label note = Caption(9, false);
	private readonly TextBox user = new TextBox { Dock = DockStyle.Fill, MaxLength = 300, AccessibleName = "门户用户名" };
	private readonly TextBox password = new TextBox { Dock = DockStyle.Fill, MaxLength = 300, UseSystemPasswordChar = true, AccessibleName = "门户密码" };
	private readonly CheckBox remember = new CheckBox { AutoSize = true, Text = "在这台电脑上记住密码", Margin = new Padding(2, 7, 2, 2) };
	private readonly TableLayoutPanel account = new TableLayoutPanel();
	private readonly TextBox diagnostic = new TextBox { Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
		BackColor = Color.White, AccessibleName = "详细检测结果", Dock = DockStyle.Top, Height = 108, Visible = false };
	private readonly Button next = ButtonFor("重新检测", true);
	private readonly Button again = ButtonFor("重新检测");
	private readonly Button close = ButtonFor("稍后再说");
	private readonly Button more = ButtonFor("查看详情");
	private readonly Button forget = ButtonFor("忘记密码");
	private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
	private readonly TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true, Margin = Padding.Empty };
	private string address = "";
	private string certificatePath;
	private string fingerprint = "";
	private string details = "";
	private bool busy;
	private bool installing;
	private bool waitingForSettings;
	private bool restartRequested;
	private bool storedLoaded;
	private bool dead => lifetime.IsCancellationRequested || IsDisposed || Disposing;
	private Next stage;
	internal string Summary { get; private set; } = "";

	internal PortalSetupDialog(PortalOptions options, bool resumed = false)
	{
		this.options = options;
		this.resumed = resumed;
		certificatePath = options.CertificatePath ?? "";
		SuspendLayout();
		Text = "一键配置 · 北邮校园跑模拟器";
		Font = new Font("Microsoft YaHei UI", 10f);
		BackColor = Color.White;
		ForeColor = Ink;
		AutoScaleDimensions = new SizeF(96f, 96f);
		AutoScaleMode = AutoScaleMode.Dpi;
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		ShowInTaskbar = false;
		ClientSize = new Size(620, 422);
		MinimumSize = new Size(470, 390);
		Padding = new Padding(20, 16, 20, 12);

		var strip = new TableLayoutPanel { Dock = DockStyle.Top, Height = 45, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
		string[] captions = { "1   检查组件", "2   开启门户", "3   验证并连接" };
		for (int i = 0; i < steps.Length; i++)
		{
			strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
			steps[i] = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = captions[i],
				Font = new Font(Font, FontStyle.Bold), Margin = new Padding(i == 0 ? 0 : 3, 0, 0, 6) };
			strip.Controls.Add(steps[i], i, 0);
		}
		var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 8, 0, 0) };
		footer.Controls.AddRange(new Control[] { next, close, again, more });
		Controls.Add(scroll);
		Controls.Add(footer);
		Controls.Add(strip);
		scroll.Controls.Add(body);
		body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		body.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
		heading.Margin = new Padding(0, 12, 0, 6);
		body.Controls.Add(heading);
		body.Controls.Add(detail);
		ForAccount();
		body.Controls.Add(endpoint);
		body.Controls.Add(account);
		body.Controls.Add(note);
		body.Controls.Add(diagnostic);
		scroll.ClientSizeChanged += delegate { LimitText(); };
		user.Text = options.User ?? "";
		user.TextChanged += delegate { if (storedLoaded) { password.Clear(); storedLoaded = false; } };
		password.TextChanged += delegate { storedLoaded = false; };
		remember.Checked = options.RememberPassword;
		next.Click += async delegate { await ContinueAsync(); };
		again.Click += async delegate { await InspectAsync(false); };
		close.Click += delegate { Close(); };
		forget.Click += delegate { Forget(); };
		more.Click += delegate
		{
			diagnostic.Visible = !diagnostic.Visible;
			more.Text = diagnostic.Visible ? "收起详情" : "查看详情";
			if (diagnostic.Visible) scroll.ScrollControlIntoView(diagnostic);
		};
		CancelButton = close;
		Shown += async delegate { LimitText(); await InspectAsync(!resumed); };
		Activated += delegate
		{
			if (!waitingForSettings || busy || dead) return;
			waitingForSettings = false;
			BeginInvoke(new Action(async () => { if (!dead && !busy) await InspectAsync(false); }));
		};
		FormClosing += delegate(object sender, FormClosingEventArgs e)
		{
			if (installing && e.CloseReason == CloseReason.UserClosing)
			{
				e.Cancel = true;
				note.Text = "Windows 正在配置组件，请等它完成后再关闭。";
				return;
			}
			lifetime.Cancel();
			password.Clear();
		};
		SetPage(0, "正在读取本机设置", "只检查状态，不会开始模拟。", Next.Inspect, "检测中…");
		SetBusy(true);
		ResumeLayout(true);
	}

	private void ForAccount()
	{
		account.ColumnCount = 2;
		account.Dock = DockStyle.Top;
		account.AutoSize = true;
		account.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		account.Margin = new Padding(0, 5, 0, 3);
		account.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		account.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		for (int i = 0; i < 3; i++) account.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		for (int i = 0; i < 2; i++)
		{
			var label = Caption(10, false);
			label.Text = i == 0 ? "门户用户名" : "门户密码";
			label.Margin = new Padding(0, 6, 10, 6);
			label.Anchor = AnchorStyles.Left;
			account.Controls.Add(label, 0, i);
			account.Controls.Add(i == 0 ? user : password, 1, i);
		}
		var line = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = Padding.Empty };
		line.Controls.AddRange(new Control[] { remember, forget });
		account.Controls.Add(line, 1, 2);
	}

	private static Label Caption(float size, bool bold) => new Label
	{
		AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false,
		Margin = new Padding(0, 5, 0, 5), Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
		ForeColor = bold ? Ink : Muted, TextAlign = ContentAlignment.MiddleLeft
	};

	private static Button ButtonFor(string text, bool primary = false)
	{
		var b = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
			FlatStyle = FlatStyle.Flat, BackColor = primary ? Teal : Color.White, ForeColor = primary ? Color.White : Ink,
			Text = text, Cursor = Cursors.Hand, Padding = new Padding(8, 4, 8, 4), Margin = new Padding(5, 3, 0, 3) };
		b.FlatAppearance.BorderColor = primary ? Teal : Color.FromArgb(195, 210, 203);
		return b;
	}

	protected override void OnLoad(EventArgs e)
	{
		Size screen = Screen.FromControl(Owner ?? this).WorkingArea.Size;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, screen.Width), Math.Min(MinimumSize.Height, screen.Height));
		Size = new Size(Math.Min(Width, screen.Width), Math.Min(Height, screen.Height));
		base.OnLoad(e);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !lifetime.IsCancellationRequested)
		{
			lifetime.Cancel();
		}
		base.Dispose(disposing);
	}

	private void LimitText()
	{
		int width = Math.Max(100, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6);
		foreach (Label label in new[] { heading, detail, endpoint, note }) label.MaximumSize = new Size(width, 0);
	}

	private void SetPage(int index, string title, string text, Next action, string primary, string hint = "", bool problem = false)
	{
		if (dead) return;
		stage = action;
		heading.Text = title;
		heading.ForeColor = problem ? Warning : Ink;
		detail.Text = text;
		account.Visible = action == Next.Connect;
		endpoint.Visible = address.Length > 0 && (action == Next.Connect || action == Next.Finish);
		endpoint.Text = "本机地址  " + address;
		note.Text = hint;
		note.Visible = hint.Length > 0;
		for (int i = 0; i < steps.Length; i++)
		{
			steps[i].ForeColor = i == index ? Color.White : (i < index ? Teal : Muted);
			steps[i].BackColor = i == index ? Teal : (i < index ? Color.FromArgb(221, 242, 233) : Color.FromArgb(240, 244, 241));
		}
		next.Text = primary;
		again.Visible = action != Next.Inspect && action != Next.Finish;
		close.Text = action == Next.Restart ? "稍后重启" : "返回";
		more.Visible = details.Length != 0;
		diagnostic.Text = details;
		diagnostic.Visible = false;
		more.Text = "查看详情";
		forget.Visible = options.RememberPassword || options.SavedSecretUnreadable;
		AcceptButton = action == Next.Connect || action == Next.Finish ? next : null;
		scroll.AutoScrollPosition = Point.Empty;
	}

	private void SetBusy(bool value)
	{
		if (dead) return;
		busy = value;
		next.Enabled = again.Enabled = account.Enabled = !value && !restartRequested;
		close.Enabled = !installing;
		UseWaitCursor = value && !installing;
	}

	private async Task ContinueAsync()
	{
		if (busy || dead || restartRequested) return;
		switch (stage)
		{
			case Next.Configure: await InspectAsync(true); break;
			case Next.Settings: OpenSettings(); break;
			case Next.Restart: Restart(); break;
			case Next.Finish: DialogResult = DialogResult.OK; break;
			case Next.AutoCertificate: certificatePath = ""; password.Clear(); await InspectAsync(false); break;
			case Next.Connect:
				SetBusy(true);
				try { await ConnectAsync(); }
				finally
				{
					SetBusy(false);
					if (!dead && stage == Next.Connect) FocusLogin();
				}
				break;
			default: await InspectAsync(true); break;
		}
	}

	private void OpenSettings()
	{
		try
		{
			waitingForSettings = true;
			using var process = Process.Start(new ProcessStartInfo("ms-settings:developers") { UseShellExecute = true });
			note.Text = "在 Windows 中设置完成后，切回这里会自动重新检测。也可以点“重新检测”。";
			note.Visible = true;
		}
		catch (Exception)
		{
			waitingForSettings = false;
			note.Text = "请在 Windows 设置里搜索“开发人员模式”。完成后切回这里点“重新检测”。";
			note.Visible = true;
		}
	}

	private void Restart()
	{
		if (MessageBox.Show(this, "请先保存其他程序里正在编辑的内容。\n\n现在重启电脑吗？你下次登录时会自动打开一次配置窗口，不会开始模拟。", "确认重启",
			MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
		try
		{
			PortalResume.RestartAfterConfirmation();
			restartRequested = true;
			SetBusy(false);
			note.Text = "已请求 Windows 重启。若重启被取消，可以稍后手动重启并再次打开配置。";
			note.Visible = true;
		}
		catch (Exception e)
		{
			note.Text = "未能自动重启。请手动重启，登录后点“一键配置”。 " + e.Message;
			note.Visible = true;
		}
	}

	private static bool NeedsChanges(PortalSetupReport r) =>
		r.Status == "NeedsAdmin" || r.Status == "NeedsSource";

	private async Task InspectAsync(bool offerSetup)
	{
		if (dead || installing || restartRequested) return;
		SetBusy(true);
		waitingForSettings = false;
		details = "";
		address = fingerprint = "";
		password.Clear();
		SetPage(0, resumed ? "继续上次的配置" : "检查这台电脑", "正在检查开发者组件、设备门户和本机 HTTPS 地址。", Next.Inspect, "检测中…");
		try
		{
			var r = await PortalSetupRunner.InspectAsync();
			if (dead) return;
			details = r.Describe();
			if (NeedsChanges(r) && offerSetup)
			{
				string consent = r.Message + "\n\n按需使用内置包离线安装组件、开启开发人员模式或启动已配置的设备门户服务。门户可以通过网络访问，请保持身份验证开启。不会改密码或自动重启。\n\n继续配置吗？";
				if (MessageBox.Show(this, consent, "允许配置 Windows 吗？", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
				{
					installing = true;
					SetBusy(true);
					SetPage(0, "正在配置 Windows", "请确认 Windows 的管理员提示。安装离线组件可能需要几分钟，这期间请保留本窗口。", Next.Inspect, "配置中…");
					var time = Stopwatch.StartNew();
					using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
					timer.Tick += delegate { if (!dead) heading.Text = "正在配置 Windows    " + time.Elapsed.ToString(@"mm\:ss"); };
					timer.Start();
					try { r = await PortalSetupRunner.ConfigureAsync(); }
					finally { timer.Stop(); installing = false; }
					if (dead) return;
					details = r.Describe();
				}
			}
			if (r.RestartRequired || r.Status == "RestartRequired")
			{
				SetPage(0,"保存好工作后再重启",r.Message,Next.Restart,"现在重启…",
					"选择“现在重启”后，登录时会自动打开一次此窗口。也可以稍后手动重启，再点“一键配置”。");
			}
			else if (r.Status == "Ready")
			{
				await VerifyLocalAsync(r);
			}
			else if (r.Status == "NeedsSettings" || r.Status == "Unsupported")
			{
				SetPage(1, r.Status == "Unsupported" ? "内置组件不适用于这台电脑" : "还差 Windows 里的设置",
					r.Message, Next.Settings, "打开 Windows 设置",
					"开启“开发人员模式”和“设备门户”，保留身份验证。保存账号后，切回这里继续。", r.Status == "Unsupported");
			}
			else if (NeedsChanges(r) || r.Status == "Canceled")
			{
				SetPage(0,"配置尚未完成",r.Message,Next.Configure,"继续配置","只使用程序内置的离线组件，无需选择镜像。");
			}
			else
			{
				SetPage(0, r.Status == "Blocked" ? "此电脑受策略限制" : "这一步没有完成", r.Message, Next.Inspect, "重新检测", "可点“查看详情”检查原因。", true);
			}
		}
		catch (Exception e)
		{
			if (dead) return;
			details += Environment.NewLine + e.GetBaseException().Message;
			SetPage(0, "检测没有完成", "请查看详情，确认 Windows 组件状态后重试。", Next.Inspect, "重新检测", "", true);
		}
		finally
		{
			if (!dead)
			{
				SetBusy(false);
				if (stage == Next.Connect) FocusLogin();
			}
		}
	}

	private void FocusLogin()
	{
		TextBox target = user.TextLength == 0 ? user : password;
		target.Focus();
		target.SelectAll();
	}

	private void ShowLogin(string message = "", bool error = false)
	{
		SetPage(2, error ? "再核对一下门户账号" : "证书已核对，请登录",
			message.Length == 0 ? "填写你在 Windows「设备门户」里设置的用户名和密码。连接成功后会自动保存设置。" : message,
			Next.Connect, "连接并保存", "不勾选时，密码只在本次运行中使用。勾选后由当前 Windows 账户保护。", error);
	}

	private async Task VerifyLocalAsync(PortalSetupReport report)
	{
		address = PortalOptions.DetectHttpsAddress();
		if (string.IsNullOrEmpty(address) || address != report.PortalAddress || !report.PortReachable)
		{
			SetPage(1, "门户端口还在变化", "等几秒钟再试一次。", Next.Inspect, "重新检测", "", true);
			return;
		}
		SetPage(2, "核对本机证书", "正在核对 " + address + "。此时不会发送账号或密码。", Next.Inspect, "核对中…");
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
		timeout.CancelAfter(TimeSpan.FromSeconds(12));
		try
		{
			using var session = new PortalSession(address, "", "", certificatePath) { CollectCertificateReport = true };
			byte[] peer = await session.ReadServerCertificateAsync(timeout.Token);
			if (dead) return;
			fingerprint = PortalTls.Fingerprint(peer);
			details += Environment.NewLine + session.CertificateReport;
		}
		catch (Exception e)
		{
			if (dead) return;
			details += Environment.NewLine + e.GetBaseException().Message;
			bool manual = certificatePath.Length > 0;
			SetPage(2, "还不能确认门户证书",
				manual ? "指定的证书文件不可用或与门户不匹配。可改用本机自动核对，或返回主窗口的高级设置重新选择。" :
				"请确认设备门户已开启、系统时间正确。仍有问题时，请返回主窗口，在高级设置中选择已核对的门户公有证书。",
				manual ? Next.AutoCertificate : Next.Inspect, manual ? "改用自动核对" : "重新检测", "没有发送密码，也没有更改 Windows 的证书信任。", true);
			return;
		}
		if (options.SavedSecretUnreadable)
		{
			ShowLogin("Windows 无法读取上次保存的密码。请重新填写。", true);
			return;
		}
		if (options.RememberPassword && !string.Equals(options.PeerSha256, fingerprint, StringComparison.OrdinalIgnoreCase))
		{
			ShowLogin("本机证书已更换，原密码没有发送。请核实下面的地址，再重新登录。", true);
			return;
		}
		if (options.Password.Length > 0 && options.User == user.Text && options.Address == address &&
			options.CertificatePath == certificatePath && options.PeerSha256 == fingerprint)
		{
			password.Text = options.Password;
			storedLoaded = true;
			ShowLogin();
			await ConnectAsync();
			return;
		}
		ShowLogin();
	}

	private async Task ConnectAsync()
	{
		if (dead) return;
		string login = user.Text.Trim();
		if (string.IsNullOrEmpty(login) || login.Contains(":") || password.TextLength == 0)
		{
			ShowLogin("请输入门户用户名和密码。用户名不能含冒号。", true);
			return;
		}
		bool connected = false;
		try
		{
			if (fingerprint.Length != 64 || address != PortalOptions.DetectHttpsAddress())
			{
				password.Clear();
				SetPage(1, "门户地址已变化", "请重新检测地址和证书，再登录。", Next.Inspect, "重新检测", "", true);
				return;
			}
			heading.Text = "验证账号和定位接口";
			detail.Text = "正在检查连接。不会开启或修改位置覆盖。";
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
			timeout.CancelAfter(TimeSpan.FromSeconds(12));
			using var session = new PortalSession(address, login, password.Text, certificatePath, fingerprint);
			bool inUse = await session.TestConnectionAsync(timeout.Token);
			if (dead) return;
			connected = true;
			options.Apply(true, address, login, password.Text, certificatePath, remember.Checked, fingerprint);
			PortalResume.ClearIfOwned();
			Summary = inUse ? "已连接，门户已有定位覆盖。请先在原会话关闭，或在门户 Location 页面关闭 Override。" :
				"配置完成。要向 Windows 发送位置，请点“开始模拟”。";
			SetPage(2, inUse ? "已连接，位置正在被占用" : "配置完成", Summary, Next.Finish, "返回主窗口", "", inUse);
			if (!inUse) DialogResult = DialogResult.OK;
		}
		catch (Exception e)
		{
			if (dead) return;
			details += Environment.NewLine + e.GetBaseException().Message;
			if (connected)
			{
				ShowLogin("连接正常，但保存失败。可取消“记住密码”后重试。", true);
				return;
			}
			password.Clear();
			if (e is HttpRequestException || e is OperationCanceledException || e is System.Security.Authentication.AuthenticationException)
				SetPage(2, "连接中断", "请确认设备门户仍然开启。重新检测后再登录。", Next.Inspect, "重新检测", "", true);
			else if (e.Message.Contains("401") || e.Message.Contains("403"))
				ShowLogin("门户没有接受这组账号和密码。请填写设备门户里的账号，不要填写 Windows 开机 PIN。", true);
			else
				SetPage(2, "未能验证定位接口", "请查看详情，确认设备门户可以正常访问。", Next.Inspect, "重新检测", "", true);
		}
	}

	private void Forget()
	{
		try
		{
			options.ForgetPassword();
			password.Clear();
			remember.Checked = false;
			forget.Visible = false;
			ShowLogin("已清除本机保存的密码。需要连接时请重新填写。");
		}
		catch (Exception) { ShowLogin("清除失败，请检查当前账户是否可以保存设置。", true); }
	}
}
