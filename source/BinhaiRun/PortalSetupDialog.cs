using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TrackSystem;

namespace BinhaiRun;

internal sealed partial class PortalSetupDialog : Form
{
	private enum Next { Inspect, Configure, Settings, Restart, Connect }
	private enum Activity { Idle, Checking, Installing, Authenticating }

	private readonly PortalOptions options;
	private readonly bool resumed;
	private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
	private Activity activity;
	private Next stage;
	private bool waitingForSettings;
	private bool restartRequested;
	private bool allowAutomatic;
	private bool canLoadPassword = true;
	private bool loadedPassword;
	private bool updating;
	private string manualDraft;
	private string verifiedAddress = "";
	private string verifiedPeer = "";
	private string passwordAddress = "";
	private string passwordPeer = "";
	private int addressRevision;
	private bool dead => lifetime.IsCancellationRequested || IsDisposed || Disposing;
	internal string Summary { get; private set; } = "";

	internal PortalSetupDialog(PortalOptions options, bool resumed = false, bool advanced = false)
	{
		this.options = options;
		this.resumed = resumed;
		allowAutomatic = !advanced && !resumed;
		SuspendLayout();
		BuildLayout(advanced || options.ManualAddress);
		user.Text = options.User;
		remember.Checked = options.RememberPassword;
		manual.Checked = options.ManualAddress;
		if (manual.Checked) manualDraft = options.Address;
		RefreshAddress();
		manual.CheckedChanged += delegate { AddressEdited(true); };
		address.TextChanged += delegate { if (!updating && manual.Checked) AddressEdited(false); };
		user.TextChanged += delegate { if (!updating) DiscardPassword(changedIdentity: true); };
		remember.CheckedChanged += delegate
		{
			if (updating) return;
			if (loadedPassword) DiscardPassword();
			else MarkEdited();
		};
		password.TextChanged += delegate
		{
			if (updating || dead) return;
			MarkEdited();
			loadedPassword = false;
			passwordAddress = verifiedAddress;
			passwordPeer = verifiedPeer;
			if (passwordAddress.Length == 0)
			{
				try { passwordAddress = Resolve(); }
				catch (Exception) { /* Windows has not supplied a usable address yet. */ }
			}
		};
		next.Click += async delegate { await ContinueAsync(); };
		again.Click += async delegate { await InspectAsync(false); };
		close.Click += delegate { Close(); };
		toggle.Click += delegate { ToggleAdvanced(); };
		settings.Click += delegate { OpenSettings(); };
		home.Click += delegate { Open("门户首页", Resolve); };
		location.Click += delegate { Open("位置权限", () => "ms-settings:privacy-location"); };
		help.Click += delegate
		{
			using var dialog = new HelpDialog();
			dialog.ShowInitialSetup();
			dialog.ShowDialog(this);
		};
		route.Click += delegate { RouteOnly(); };
		forget.Click += delegate { Forget(); };
		more.Click += delegate
		{
			showDetails = !showDetails;
			UpdateControls();
			if (showDetails) scroll.ScrollControlIntoView(diagnostic);
		};
		diagnostic.TextChanged += delegate { copy.Text = "复制结果"; };
		copy.Click += delegate
		{
			try { Clipboard.SetText(diagnostic.Text); copy.Text = "已复制"; }
			catch (Exception) { Notice("剪贴板正忙，请稍后再试。"); }
		};
		Shown += async delegate { LimitText(); await InspectAsync(allowAutomatic); };
		Deactivate += delegate
		{
			if (!dead && activity == Activity.Idle && stage == Next.Settings) waitingForSettings = true;
		};
		Activated += delegate
		{
			if (!waitingForSettings || activity != Activity.Idle || dead) return;
			waitingForSettings = false;
			BeginInvoke(new Action(async () => { if (!dead) await InspectAsync(false); }));
		};
		FormClosing += delegate(object sender, FormClosingEventArgs e)
		{
			if (activity == Activity.Installing && e.CloseReason == CloseReason.UserClosing)
			{
				e.Cancel = true;
				Notice("Windows 正在配置组件，请等它完成后再关闭。");
				return;
			}
			lifetime.Cancel();
			password.Clear();
		};
		Page(0, "正在读取本机设置", "只检查状态，不会开始模拟。", Next.Inspect, "检测中…");
		ResumeLayout(true);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !lifetime.IsCancellationRequested) lifetime.Cancel();
		base.Dispose(disposing);
	}

	private void MarkEdited()
	{
		allowAutomatic = false;
		canLoadPassword = false;
	}

	private void DiscardPassword(bool changedIdentity = false)
	{
		MarkEdited();
		updating = true;
		try
		{
			password.Clear();
			if (changedIdentity) remember.Checked = false;
		}
		finally { updating = false; }
		loadedPassword = false;
		passwordAddress = passwordPeer = "";
	}

	private string Resolve() => PortalEndpoint.Resolve(manual.Checked, address.Text.Trim());

	private void RefreshAddress()
	{
		updating = true;
		try
		{
			address.ReadOnly = !manual.Checked;
			if (!manual.Checked) address.Text = PortalEndpoint.DetectHttpsAddress();
			else if (manualDraft != null && address.Text != manualDraft) address.Text = manualDraft;
			endpoint.Text = PortalEndpoint.Describe(manual.Checked, Resolve());
			endpoint.ForeColor = AppTheme.Accent;
		}
		catch (Exception error)
		{
			endpoint.Text = PortalEndpoint.Describe(manual.Checked, "") + Environment.NewLine + error.Message;
			endpoint.ForeColor = AppTheme.Warning;
		}
		finally { updating = false; }
	}

	private void AddressEdited(bool switched)
	{
		if (dead) return;
		if (manual.Checked && !switched) manualDraft = address.Text;
		addressRevision++;
		DiscardPassword(changedIdentity: true);
		verifiedAddress = verifiedPeer = "";
		RefreshAddress();
		if (activity == Activity.Idle && (stage == Next.Connect || stage == Next.Inspect))
		{
			diagnostic.Clear();
			Page(2, "地址已更改", "请重新检测，核对地址和证书后再登录。", Next.Inspect, "重新检测");
		}
		if (switched && manual.Checked) { address.Focus(); address.SelectAll(); }
		if (manual.Checked && address.Focused) scroll.ScrollControlIntoView(addressLine);
	}

	private void Notice(string message)
	{
		if (dead) return;
		note.Text = message;
		note.Visible = true;
		scroll.ScrollControlIntoView(note);
	}

	private void Open(string name, Func<string> target)
	{
		try { using var process = Process.Start(new ProcessStartInfo(target()) { UseShellExecute = true }); }
		catch (Exception e) { Notice("无法打开" + name + "。" + e.Message); }
	}

	private void OpenSettings()
	{
		allowAutomatic = false;
		waitingForSettings = true;
		try
		{
			using var process = Process.Start(new ProcessStartInfo("ms-settings:developers") { UseShellExecute = true });
			Notice("在 Windows 里保存门户账号后，切回这里会自动重新检测。也可以点“重新检测”。");
		}
		catch (Exception)
		{
			waitingForSettings = false;
			Notice("请在 Windows 设置里搜索“开发人员模式”。完成后切回这里点“重新检测”。");
		}
	}

	private void Restart()
	{
		if (MessageBox.Show(this, "请先保存其他程序里正在编辑的内容。\n\n现在重启电脑吗？下次登录时会自动打开一次配置窗口，不会开始模拟。", "确认重启",
			MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
		try
		{
			PortalResume.RestartAfterConfirmation();
			restartRequested = true;
			UpdateControls();
			Notice("已请求 Windows 重启。若重启被取消，可以稍后手动重启并再次打开配置。");
		}
		catch (Exception e) { Notice("未能自动重启。请手动重启，登录后点“一键配置”。" + e.Message); }
	}

	private void RouteOnly()
	{
		try
		{
			options.SetRouteOnly();
			Summary = "已切换到只看路线。预览不会更改 Windows 定位。";
			DialogResult = DialogResult.OK;
		}
		catch (Exception e) { Notice("无法保存预览模式。" + e.Message); }
	}

	private void Forget()
	{
		try
		{
			options.ForgetPassword();
			DiscardPassword();
			remember.Checked = false;
			UpdateControls();
			Notice("已清除本机保存的密码。需要连接时请重新填写。");
		}
		catch (Exception e) { Notice("未能清除密码。" + e.Message); }
	}

	private async Task ContinueAsync()
	{
		if (activity != Activity.Idle || dead || restartRequested) return;
		switch (stage)
		{
			case Next.Configure: await InspectAsync(true); break;
			case Next.Settings: OpenSettings(); break;
			case Next.Restart: Restart(); break;
			case Next.Connect:
				try { await ConnectAsync(); }
				finally { Idle(); }
				break;
			default: await InspectAsync(false); break;
		}
	}

	private void Idle()
	{
		if (dead) return;
		activity = Activity.Idle;
		UpdateControls();
		if (stage == Next.Connect && !expanded)
		{
			TextBox field = user.TextLength == 0 ? user : password;
			field.Focus();
			field.SelectAll();
		}
	}

	private static bool NeedsChanges(PortalSetupReport report) =>
		report.Status == "NeedsAdmin" || report.Status == "NeedsSource";

	private async Task<PortalSetupReport> ConfigureAsync(PortalSetupReport report)
	{
		string consent = report.Message + "\n\n程序会按需使用内置包离线安装组件、开启开发人员模式或启动已配置的设备门户服务。门户可以通过网络访问，请保持身份验证开启。不会改密码或自动重启。\n\n继续配置吗？";
		if (MessageBox.Show(this, consent, "允许配置 Windows 吗？", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
			MessageBoxDefaultButton.Button2) != DialogResult.Yes) return report;
		activity = Activity.Installing;
		Page(0, "正在配置 Windows", "请确认 Windows 的管理员提示。安装离线组件可能需要几分钟，这期间请保留本窗口。", Next.Inspect, "配置中…");
		var time = Stopwatch.StartNew();
		using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
		timer.Tick += delegate { if (!dead) heading.Text = "正在配置 Windows    " + time.Elapsed.ToString(@"mm\:ss"); };
		timer.Start();
		try { return await PortalSetupRunner.ConfigureAsync(); }
		finally { timer.Stop(); activity = Activity.Checking; }
	}

	// The service may be running while its registered port is still pending. Only
	// probe an explicitly different local endpoint after Windows' authentication check.
	private bool HasAlternateEndpoint(PortalSetupReport report)
	{
		if (report.Status != "Starting" || report.ServiceState != "Running" || !manual.Checked) return false;
		try { return Resolve() != report.PortalAddress; }
		catch (ArgumentException) { return true; } // Show the input error immediately.
		catch (InvalidOperationException) { return false; }
	}

	private async Task<PortalSetupReport> WaitForStartupAsync(PortalSetupReport report)
	{
		// One deadline spans all anonymous retries, even if an individual inspection is slow.
		allowAutomatic = false;
		Page(1, "设备门户正在启动", report.Message, Next.Inspect, "等待中…",
			"最多等待 20 秒。可以先填写高级设置，也可以直接关闭。");
		using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
		deadline.CancelAfter(TimeSpan.FromSeconds(20));
		Task expired = Task.Delay(Timeout.Infinite, deadline.Token);
		try
		{
			while (report.Status == "Starting" && !HasAlternateEndpoint(report))
			{
				await Task.Delay(1200, deadline.Token);
				Task<PortalSetupReport> check = PortalSetupRunner.InspectAsync();
				if (await Task.WhenAny(check, expired) != check) break;
				var current = await check;
				deadline.Token.ThrowIfCancellationRequested();
				report = current;
				RefreshAddress();
			}
		}
		catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
		finally { deadline.Cancel(); }
		return report;
	}

	private async Task InspectAsync(bool offerSetup)
	{
		if (dead || activity != Activity.Idle || restartRequested) return;
		bool requested = stage == Next.Configure && offerSetup;
		activity = Activity.Checking;
		waitingForSettings = false;
		diagnostic.Clear();
		RefreshAddress();
		Page(0, resumed ? "继续上次的配置" : "检查这台电脑", "正在检查开发者组件、设备门户和本机 HTTPS 地址。", Next.Inspect, "检测中…");
		try
		{
			var report = await PortalSetupRunner.InspectAsync();
			if (dead) return;
			diagnostic.Text = report.Describe();
			if (NeedsChanges(report) && offerSetup && (allowAutomatic || requested))
				report = await ConfigureAsync(report);
			if (dead) return;
			if (report.Status == "Starting") report = await WaitForStartupAsync(report);
			if (dead) return;
			RefreshAddress();
			diagnostic.Text = report.Describe();
			if (report.RestartRequired || report.Status == "RestartRequired")
			{
				Page(0, "保存好工作后再重启", report.Message, Next.Restart, "现在重启…",
					"选择“现在重启”后，登录时会自动打开一次此窗口。也可以稍后手动重启，再点“一键配置”。");
			}
			else if (report.Status == "Ready" || HasAlternateEndpoint(report))
			{
				await VerifyLocalAsync();
			}
			else if (report.Status == "Starting")
			{
				Page(1, "设备门户还没有就绪", report.Message, Next.Inspect, "重新检测",
					"已停止等待。请确认 Windows 设置中的设备门户已开启，稍后重试。", true);
			}
			else if (report.Status == "NeedsSettings" || report.Status == "Unsupported")
			{
				Page(1, report.Status == "Unsupported" ? "内置组件不适用于这台电脑" : "还差 Windows 里的设置",
					report.Message, Next.Settings, "打开 Windows 设置",
					"开启“开发人员模式”和“设备门户”，保留身份验证。保存账号后，切回这里继续。", report.Status == "Unsupported");
			}
			else if (NeedsChanges(report) || report.Status == "Canceled")
			{
				Page(0, "配置尚未完成", report.Message, Next.Configure, "继续配置", "只使用程序内置的离线组件，无需选择镜像。");
			}
			else
			{
				Page(0, report.Status == "Blocked" ? "此电脑受策略限制" : "检测未完成", report.Message,
					Next.Inspect, "重新检测", "可点“查看详情”检查原因。", true);
			}
		}
		catch (Exception e)
		{
			if (dead) return;
			AddDetails(e.Message);
			Page(0, "检测未完成", e.Message, Next.Inspect, "重新检测", "", true);
		}
		finally { allowAutomatic = false; Idle(); }
	}

	private void AddDetails(string text)
	{
		if (!string.IsNullOrWhiteSpace(text)) diagnostic.AppendText(Environment.NewLine + text);
	}

	private void Login(string message = "", bool error = false)
	{
		Page(2, error ? "请核对门户账号" : "证书已核对，请登录",
			message.Length == 0 ? "填写你在 Windows「设备门户」里设置的用户名和密码。" : message,
			Next.Connect, "连接并保存", "默认只在本次运行中使用密码。勾选后由当前 Windows 账户保护。", error);
	}

	private void AddressChanged(bool keepNewDraft = false)
	{
		if (!keepNewDraft) DiscardPassword(changedIdentity: true);
		diagnostic.Clear();
		verifiedAddress = verifiedPeer = "";
		RefreshAddress();
		Page(2, "地址已更改", "请重新检测，核对地址和证书后再登录。", Next.Inspect, "重新检测", "", true);
	}

	private async Task VerifyLocalAsync()
	{
		int revision = addressRevision;
		string target, fingerprint;
		try
		{
			target = Resolve();
			AddDetails("本次核对的 HTTPS 地址　" + target);
			Page(2, "核对本机证书", "正在核对 " + target + "。此时不会发送账号或密码。", Next.Inspect, "核对中…");
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
			timeout.CancelAfter(TimeSpan.FromSeconds(20));
			using var session = new PortalSession(target, "", "") { CollectCertificateReport = true };
			byte[] peer;
			try { peer = await session.ReadServerCertificateAsync(timeout.Token); }
			finally { if (!dead) AddDetails(session.CertificateReport); }
			if (dead) return;
			timeout.Token.ThrowIfCancellationRequested();
			if (revision != addressRevision) { AddressChanged(keepNewDraft: true); return; }
			if (target != Resolve()) { AddressChanged(); return; }
			fingerprint = PortalTls.Fingerprint(peer);
		}
		catch (Exception e)
		{
			if (dead) return;
			if (revision != addressRevision) { AddressChanged(keepNewDraft: true); return; }
			string reason = e is OperationCanceledException ? "设备门户未在限定时间内响应。请确认服务已启动，端口正确。" : e.Message;
			AddDetails(reason);
			Page(2, "未能核对本机门户", reason, Next.Inspect, "重新检测",
				"没有发送密码。请检查本机地址和系统时间，再重新检测。", true);
			return;
		}

		verifiedAddress = target;
		verifiedPeer = fingerprint;
		bool samePeer(string hash) => string.Equals(hash, fingerprint, StringComparison.OrdinalIgnoreCase);
		if (password.TextLength != 0 && ((passwordAddress.Length != 0 && passwordAddress != target) ||
			(passwordPeer.Length != 0 && !samePeer(passwordPeer))))
		{
			DiscardPassword(changedIdentity: true);
			Login("地址或证书已变化。请核对本机地址，重新填写密码。", true);
			return;
		}
		passwordAddress = target;
		passwordPeer = fingerprint;
		if (canLoadPassword && options.SavedSecretUnreadable)
		{
			Login("旧设置中的密码不能继续使用。请核对本机地址并重新登录。", true);
			return;
		}
		if (canLoadPassword && options.Password.Length > 0 && options.User == user.Text &&
			options.ManualAddress == manual.Checked)
		{
			if (options.Address != target || !samePeer(options.PeerSha256))
			{
				DiscardPassword(changedIdentity: true);
				Login("本机地址或证书已变化。原密码没有发送，请核实地址后重新登录。", true);
				return;
			}
			updating = true;
			try { password.Text = options.Password; }
			finally { updating = false; }
			loadedPassword = true;
			if (allowAutomatic && options.Enabled && options.RememberPassword)
			{
				allowAutomatic = false;
				await ConnectAsync();
				return;
			}
		}
		Login();
	}

	private async Task ConnectAsync()
	{
		if (dead) return;
		string login = user.Text.Trim();
		if (!PortalOptions.ValidUser(login) || password.TextLength == 0)
		{
			Login("请输入门户用户名和密码。用户名不能含冒号。", true);
			return;
		}
		bool connected = false;
		try
		{
			if (verifiedPeer.Length != 64 || verifiedAddress != Resolve()) { AddressChanged(); return; }
			activity = Activity.Authenticating;
			Page(2, "验证账号和定位接口", "正在检查连接，不会开启或修改位置覆盖。", Next.Connect, "连接中…");
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
			timeout.CancelAfter(TimeSpan.FromSeconds(20));
			using var session = new PortalSession(verifiedAddress, login, password.Text, "", verifiedPeer);
			bool inUse = await session.TestConnectionAsync(timeout.Token);
			if (dead) return;
			timeout.Token.ThrowIfCancellationRequested();
			connected = true;
			if (verifiedAddress != Resolve()) { AddressChanged(); return; }
			options.Apply(true, verifiedAddress, login, password.Text, manual.Checked, remember.Checked, verifiedPeer);
			PortalResume.ClearIfOwned();
			Summary = inUse ? "已连接，门户已有定位覆盖。请先在原会话关闭，或在门户 Location 页面关闭 Override。" :
				"配置完成。要向 Windows 发送位置，请点“开始模拟”。";
			DialogResult = DialogResult.OK;
		}
		catch (Exception e)
		{
			if (dead) return;
			AddDetails(e.Message);
			if (connected)
			{
				Login("已连接，但未能保存设置。" + e.Message, true);
				return;
			}
			DiscardPassword();
			if (e.Message.Contains("HTTP 401") || e.Message.Contains("HTTP 403"))
				Login("门户拒绝了登录或访问请求。请核对设备门户的账号和密码，不要填写 Windows 开机 PIN。", true);
			else
				Page(2, "未能验证门户连接", e is OperationCanceledException ? "连接超时。请确认设备门户已开启。" : e.Message,
					Next.Inspect, "重新检测", "请重新检测，核对证书后再登录。", true);
		}
	}
}
