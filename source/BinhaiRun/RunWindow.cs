using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TrackSystem;

namespace BinhaiRun;

internal sealed class RunWindow : Form
{
	private enum Phase
	{
		Ready,
		Connecting,
		Running,
		Paused,
		Stopping,
		Stopped,
		PortFailed,
		StartFailed,
		SendFailed,
		RestorePending
	}

	private const double MiniProgramPositionRate = 0.545;

	private static readonly Color Ink = AppTheme.Text;
	private static readonly Color Muted = AppTheme.Muted;
	private static readonly Color Teal = AppTheme.Accent;
	private static readonly Color Alert = AppTheme.Alert;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly CourseMap map = new CourseMap();

	private readonly ComboBox coursePicker;
	private readonly Label courseSummary;

	private readonly Label distance;

	private readonly Label pace;

	private readonly Label averagePace;

	private readonly Label elapsed;

	private readonly Label lap;

	private readonly Label previousLapTime;

	private readonly Label coords;

	private readonly Label output;

	private readonly Label systemStatus;

	private readonly Label verification;

	private readonly Label sampleResult;

	private readonly Label previousRun;

	private readonly Button start;

	private readonly Func<bool> startRefresh;

	private readonly Button autoPause;
	private readonly Label distanceStatus;
	private WeChatPauseGuard distanceGuard;
	private WeChatPauseGuard runGuard;
	private CancellationTokenSource distanceRead;
	private CancellationTokenSource pauseRequest;
	private double recognitionStartKm;
	private string missingCheckpointNotice = "";
	private double nextDistanceRead;
	private double elapsedBeforeResume;
	private bool autoPauseUsed;

	private readonly Button setup;
	private readonly Button advanced;

	private readonly HomeSampler sampler = new HomeSampler();

	private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

	private readonly Stopwatch clock = new Stopwatch();

	private readonly List<ReferenceFix> history = new List<ReferenceFix>();

	private Trajectory.ContinuousLaps stream;

	private IReadOnlyList<TrackFix> lapFixes;

	private int lastLapSeconds;

	private NmeaFeed feed;

	private NmeaFeed startingFeed;

	private Phase phase;

	private DateTime lastPortalReadbackUtc;

	private DateTime anchor;

	private int current;

	private bool regenerate;

	private bool samplingRequested;

	private readonly PortalOptions options;

	private HelpDialog helpDialog;

	private WindowsConnection windowsConnection;

	private PortalSession portal;

	private Task pendingStart = Task.FromResult(0);

	private Task pendingSend = Task.FromResult(0);

	private Task<bool> pendingStop;

	private bool externalOverride;

	private bool closing;

	private bool allowClose;

	private static Font Face(float size, bool bold)
	{
		return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
	}

	private static Label Line(string value, float size, bool bold, Color color, int height)
	{
		Label label = new Label();
		label.Text = value;
		label.Font = Face(size, bold);
		label.ForeColor = color;
		label.Height = height;
		label.Dock = DockStyle.Top;
		label.TextAlign = ContentAlignment.MiddleLeft;
		label.Margin = Padding.Empty;
		label.UseMnemonic = false;
		label.AutoEllipsis = false;
		return label;
	}

	private static Button Action(string value, bool primary)
	{
		Button button = new PillButton();
		button.Text = value;
		button.AutoSize = false;
		button.Size = new Size(116, 37);
		button.Font = Face(10.5f, bold: true);
		button.Margin = new Padding(0, 0, 8, 0);
		button.Cursor = Cursors.Hand;
		AppTheme.StyleButton(button, primary);
		return button;
	}

	private static Panel Metric(string caption, out Label value)
	{
		var block = new MetricPanel {
			Dock = DockStyle.Fill, BackColor = AppTheme.Panel,
			Margin = Padding.Empty, Padding = new Padding(10, 8, 3, 6)
		};
		value = Line("—", 16f, bold: true, Ink, 34);
		block.Controls.Add(value);
		block.Controls.Add(Line(caption, 10f, bold: true, Muted, 23));
		return block;
	}

	private sealed class DetailsPanel : Panel
	{
		protected override void OnLayout(LayoutEventArgs e)
		{
			int width = ClientSize.Width;
			base.OnLayout(e);
			// A scrollbar can narrow the viewport and wrap the instructions.
			// Recalculate the scroll range once using the new label heights.
			if (ClientSize.Width != width) base.OnLayout(e);
		}
	}

	private static int MetricGridMinimumHeight(TableLayoutPanel grid)
	{
		int tallest = 0;
		foreach (Control card in grid.Controls)
		{
			int content = card.Padding.Vertical + card.Margin.Vertical;
			foreach (Control label in card.Controls)
				content += label.Height;
			tallest = Math.Max(tallest, content);
		}
		return tallest * grid.RowCount + grid.Padding.Vertical;
	}

	internal RunWindow(PortalOptions startup, bool resume = false)
	{
		options = startup ?? new PortalOptions();
		SuspendLayout();
		Text = "北邮校园跑模拟器  v" + typeof(RunWindow).Assembly.GetName().Version.ToString(3);
		base.ClientSize = new Size(996, 650);
		var work = Screen.FromPoint(Cursor.Position).WorkingArea;
		MinimumSize = new Size(Math.Min(856, work.Width), Math.Min(608, work.Height));
		Shown += delegate {
			var bounds = Screen.FromControl(this).WorkingArea;
			MinimumSize = new Size(Math.Min(MinimumSize.Width, bounds.Width), Math.Min(MinimumSize.Height, bounds.Height));
			Size = new Size(Math.Min(Width, bounds.Width), Math.Min(Height, bounds.Height));
			if (!bounds.Contains(Bounds)) Location = new Point(Math.Max(bounds.X, Math.Min(Left, bounds.Right - Width)), Math.Max(bounds.Y, Math.Min(Top, bounds.Bottom - Height)));
		};
		base.StartPosition = FormStartPosition.CenterScreen;
		AppTheme.ApplyWindow(this);
		startRefresh = () => sampler.Start(out _, resume: autoPauseUsed);
		Font = Face(9.5f, bold: false);
		using (Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
		{
			if (icon != null)
			{
				base.Icon = (Icon)icon.Clone();
			}
		}
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			RowCount = 1,
			Padding = new Padding(16)
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52f));
		tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		base.Controls.Add(tableLayoutPanel);
		map.Margin = new Padding(0, 0, 10, 0);
		tableLayoutPanel.Controls.Add(map, 0, 0);
		Panel panel2 = new Panel
		{
			Dock = DockStyle.Fill,
			Margin = new Padding(10, 0, 0, 0)
		};
		tableLayoutPanel.Controls.Add(panel2, 1, 0);
		Panel details = new DetailsPanel
		{
			Dock = DockStyle.Fill,
			AutoScroll = true,
			Margin = Padding.Empty
		};
		panel2.Controls.Add(details);
		TableLayoutPanel tableLayoutPanel2 = new TableLayoutPanel
		{
			Dock = DockStyle.Top,
			Height = 40,
			ColumnCount = 2,
			RowCount = 1
		};
		tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		AppTheme.ThemeScrollbars(details);
		coursePicker = new CourseSelector
		{
			Name = "CoursePicker", AccessibleName = "选择跑区",
			DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
			Font = Face(14f, bold: true), ForeColor = Ink, BackColor = AppTheme.Surface,
			Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty
		};
		coursePicker.Items.AddRange(Stadium.Names);
		coursePicker.SelectedIndex = Stadium.SelectedIndex;
		coursePicker.SelectedIndexChanged += delegate
		{
			if (coursePicker.SelectedIndex == Stadium.SelectedIndex) return;
			if (!coursePicker.Enabled || closing || coursePicker.SelectedIndex < 0)
			{
				coursePicker.SelectedIndex = Stadium.SelectedIndex;
				return;
			}
			Stadium.SelectedIndex = coursePicker.SelectedIndex;
			NewCourse();
			regenerate = false;
			UpdateView();
		};
		tableLayoutPanel2.Controls.Add(coursePicker, 0, 0);
		Button button = Action("使用说明", primary: false);
		button.Size = new Size(102, 38);
		button.Margin = new Padding(9, 0, 0, 0);
		button.Anchor = AnchorStyles.Right;
		button.Click += delegate
		{
			OpenHelp();
		};
		tableLayoutPanel2.Controls.Add(button, 1, 0);
		panel2.Controls.Add(tableLayoutPanel2);
		TableLayoutPanel tableLayoutPanel3 = new TableLayoutPanel
		{
			Dock = DockStyle.Top,
			Height = 168,
			RowCount = 2,
			ColumnCount = 3,
			Margin = Padding.Empty
		};
		for (int column = 0; column < 3; column++)
			tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
		tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
		tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
		tableLayoutPanel3.Controls.Add(Metric("估算里程", out distance), 0, 0);
		tableLayoutPanel3.Controls.Add(Metric("模拟用时", out elapsed), 1, 0);
		tableLayoutPanel3.Controls.Add(Metric("跑道圈数", out lap), 2, 0);
		tableLayoutPanel3.Controls.Add(Metric("估算当前配速", out pace), 0, 1);
		tableLayoutPanel3.Controls.Add(Metric("估算平均配速", out averagePace), 1, 1);
		tableLayoutPanel3.Controls.Add(Metric("上一圈用时", out previousLapTime), 2, 1);
		foreach (Control cell in tableLayoutPanel3.Controls)
		{
			int column = tableLayoutPanel3.GetColumn(cell);
			int row = tableLayoutPanel3.GetRow(cell);
			// Even gutters between blocks, without padding at the outer edges.
			cell.Margin = new Padding(column * 3, row * 5, (2 - column) * 3, (1 - row) * 5);
		}
		var distanceRow = new TableLayoutPanel
		{
			Dock = DockStyle.Top, Height = 54, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
		};
		distanceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		distanceRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		distanceRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		courseSummary = Line("", 10f, bold: true, Muted, 32);
		courseSummary.Dock = DockStyle.Fill;
		distanceRow.Controls.Add(courseSummary, 0, 0);
		autoPause = Action("自动暂停（关）", primary: false);
		autoPause.Name = "WeChatAutoPause";
		autoPause.Width = 156;
		autoPause.Anchor = AnchorStyles.Right;
		autoPause.Margin = Padding.Empty;
		autoPause.AccessibleDescription = "开始模拟后可启用。达到本轮随机起点才读取微信跑步页，里程和打卡都达标后暂停模拟并尝试长按小程序的暂停按钮。";
		autoPause.Click += delegate { ToggleAutoPause(); };
		distanceRow.Controls.Add(autoPause, 1, 0);
		distanceStatus = Line("", 10f, bold: true, Teal, 28);
		distanceStatus.Name = "WeChatDistanceStatus";
		distanceStatus.AutoSize = true;
		distanceStatus.Visible = false;
		distanceStatus.Padding = new Padding(0, 1, 0, 9);
		start = Action("开始模拟", primary: true);
		start.Name = "RunToggle";
		start.Font = Face(11.5f, bold: true);
		start.Dock = DockStyle.Top;
		start.Height = 50;
		start.Click += async delegate
		{
			if (closing || phase == Phase.Connecting || phase == Phase.Stopping) return;
			if (phase == Phase.Running || phase == Phase.Paused || phase == Phase.RestorePending)
			{
				await StopRun();
				return;
			}
			if (options.NeedsLogin)
			{
				OpenQuickSetup(false);
				return;
			}
			pendingStart = StartRun();
			await pendingStart;
		};
		var configRow = new TableLayoutPanel
		{
			Dock = DockStyle.Top, Height = 54, ColumnCount = 2, RowCount = 1,
			Padding = new Padding(0, 9, 0, 5), Margin = Padding.Empty
		};
		configRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		configRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
		configRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
		setup = Action("一键配置", primary: false);
		advanced = Action("高级设置", primary: false);
		setup.Dock = advanced.Dock = DockStyle.Fill;
		setup.Margin = new Padding(0, 0, 4, 0);
		advanced.Margin = new Padding(4, 0, 0, 0);
		setup.Click += delegate { OpenQuickSetup(false); };
		setup.EnabledChanged += delegate
		{
			advanced.Enabled = setup.Enabled;
			coursePicker.Enabled = setup.Enabled && !closing;
		};
		advanced.Click += delegate { OpenQuickSetup(false, true); };
		configRow.Controls.Add(setup, 0, 0);
		configRow.Controls.Add(advanced, 1, 0);
		coords = Line("", 10f, bold: true, Muted, 44);
		systemStatus = Line("", 10f, bold: true, Ink, 25);
		output = Line("", 10f, bold: true, Muted, 23);
		verification = Line(SettingsSummary(), 10f, bold: true, Muted, 42);
		sampleResult = Line("", 10f, bold: true, Muted, 36);
		verification.AutoSize = (sampleResult.AutoSize = true);
		verification.Padding = new Padding(0, 7, 0, 5);
		sampleResult.Padding = new Padding(0, 10, 0, 14);
		details.ClientSizeChanged += delegate
		{
			Size size = new Size(Math.Max(1, details.ClientSize.Width - details.Padding.Horizontal), 0);
			Label label3 = sampleResult;
			Size maximumSize = (verification.MaximumSize = size);
			label3.MaximumSize = maximumSize;
			distanceStatus.MaximumSize = size;
		};
		sampler.Changed += SamplerChanged;
		previousRun = Line("", 10f, bold: true, Muted, 32);
		previousRun.Visible = false;
		previousRun.AutoEllipsis = true;
		var statusPanel = new MetricPanel
		{
			Dock = DockStyle.Top, BackColor = AppTheme.Panel,
			Padding = new Padding(14, 9, 14, 10), Height = 107
		};
		statusPanel.Controls.Add(output);
		statusPanel.Controls.Add(systemStatus);
		statusPanel.Controls.Add(Line("定位状态", 12f, bold: true, Ink, 34));
		Control[] array =
		{
			configRow,
			verification,
			distanceRow,
			distanceStatus,
			tableLayoutPanel3,
			coords,
			start,
			sampleResult,
			statusPanel,
			previousRun
		};
		for (int num3 = array.Length - 1; num3 >= 0; num3--)
		{
			details.Controls.Add(array[num3]);
		}
		// Use already-scaled control bounds for both the minimum and the
		// available space. DeviceDpi may still report 96 after WinForms
		// has enlarged the labels, padding and margins at startup.
		details.Layout += delegate
		{
			int occupied = configRow.Height + distanceRow.Height + coords.Height +
				start.Height + sampleResult.Height + statusPanel.Height;
			if (verification.Visible || !Visible) occupied += verification.Height;
			if (distanceStatus.Text.Length > 0) occupied += distanceStatus.Height;
			if (previousRun.Text.Length > 0) occupied += previousRun.Height;

			int minimum = MetricGridMinimumHeight(tableLayoutPanel3);
			int available = details.ClientSize.Height - occupied;
			// Preserve the two equally tall rows, even if that means the
			// details pane needs to scroll on a short screen.
			int target = Math.Max(minimum, Math.Min(minimum + minimum / 3, available));
			if (tableLayoutPanel3.Height != target) tableLayoutPanel3.Height = target;
		};
		timer.Interval = 45;
		timer.Tick += async delegate
		{
			await TickAt(elapsedBeforeResume + clock.Elapsed.TotalSeconds);
		};
		NewCourse();
		ShowConfiguration("");
		base.FormClosing += ClosingWindow;
		base.FormClosed += delegate
		{
			options.User = (options.Password = "");
			Shutdown();
			sampler.Changed -= SamplerChanged;
			sampler.Dispose();
			timer.Dispose();
		};
		if (resume)
		{
			base.Shown += delegate
			{
				BeginInvoke(new Action(() => { if (!IsDisposed && !Disposing && IsHandleCreated && setup.Enabled) OpenQuickSetup(true); }));
			};
		}
		else if (startup != null)
		{
			base.Shown += async delegate
			{
				pendingStart = StartRun();
				await pendingStart;
			};
		}
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		ResumeLayout(performLayout: true);
	}

	private void OpenHelp()
	{
		if (helpDialog == null || helpDialog.IsDisposed)
		{
			helpDialog = new HelpDialog();
			helpDialog.OpenPortalSettingsRequested += delegate
			{
				if (setup.Enabled)
				{
					helpDialog.Close();
					setup.PerformClick();
				}
				else
				{
					MessageBox.Show(helpDialog, "请先结束本轮模拟，再进行配置。", "一键配置", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				}
			};
			helpDialog.FormClosed += delegate
			{
				helpDialog = null;
			};
			helpDialog.Show(this);
		}
		else
		{
			if (helpDialog.WindowState == FormWindowState.Minimized)
			{
				helpDialog.WindowState = FormWindowState.Normal;
			}
			helpDialog.Activate();
		}
	}

	private void NewCourse()
	{
		byte[] array = new byte[4];
		using (RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create())
		{
			randomNumberGenerator.GetBytes(array);
		}
		RouteTemplate route = Stadium.CreateTemplate();
		courseSummary.Text = "连续跑步 · 每圈 " + route.TargetLapMeters.ToString("0.#", Inv) + " 米";
		stream = Trajectory.CreateContinuous(route, BitConverter.ToInt32(array, 0), MiniProgramPositionRate);
		lapFixes = stream.NextLap();
		lastLapSeconds = 0;
		current = 0;
		map.PreviousLap = null;
		map.Fixes = lapFixes;
		map.Current = 0;
		map.HasStarted = false;
		map.Invalidate();
	}

	private void OpenQuickSetup(bool resumed, bool advancedMode = false)
	{
		if (!setup.Enabled || !Enabled || IsDisposed || Disposing || closing || portal != null || startingFeed != null || feed != null) return;
		using var wizard = new PortalSetupDialog(options, resumed, advancedMode);
		bool saved = wizard.ShowDialog(this) == DialogResult.OK;
		ShowConfiguration(saved ? wizard.Summary : "");
	}

	private void ShowConfiguration(string message)
	{
		phase = Phase.Ready;
		UpdateAutoPauseButton();
		UpdateView();
		previousRun.Visible = previousRun.Text.Length != 0;
		bool needsLogin = options.NeedsLogin;
		UpdateRunButton();
		AppTheme.StyleButton(setup);
		verification.Visible = true;
		verification.ForeColor = Muted;
		verification.Text = string.IsNullOrEmpty(message) ? SettingsSummary() : message;
		sampleResult.ForeColor = Muted;
		sampleResult.Text = needsLogin ? "登录后可开始模拟。只想预览时，点“高级设置”里的“只看路线”。" :
			!options.Enabled ? "点击预览，再按同一按钮即可停止。" :
			"开始模拟后，微信进入跑步页时会自动刷新。";
	}

	// One action owns the session. Stopping remains available while paused,
	// including when WeChat has not yet acknowledged a pause attempt.
	private void UpdateRunButton()
	{
		bool active = phase == Phase.Running || phase == Phase.Paused;
		bool retry = phase == Phase.RestorePending;
		start.Enabled = !closing && phase != Phase.Connecting && phase != Phase.Stopping;
		start.Text = phase switch
		{
			Phase.Connecting => "正在启动…",
			Phase.Stopping => options.Enabled ? "正在恢复定位…" : "正在停止预览…",
			Phase.RestorePending => "重试恢复",
			Phase.Running or Phase.Paused => options.Enabled ? "停止并恢复定位" : "停止预览",
			_ => options.NeedsLogin ? "先登录门户" : options.Enabled ? "开始模拟" : "只看路线"
		};
		AppTheme.SetButton(start, retry ? AppTheme.Warning : active ? AppTheme.Alert : AppTheme.Primary);
	}

	private string SettingsSummary()
	{
		if (!options.Enabled)
			return "预览不改变定位。要开始模拟，请先点“一键配置”。";
		if (options.SavedSecretUnreadable)
			return "登录信息需要更新。请点“先登录门户”重新核对本机地址并登录。";
		if (options.NeedsLogin)
			return "请点“先登录门户”确认当前地址并登录。保存后再点“开始模拟”。";
		string mode = options.ManualAddress ? "手动地址" : "自动检测";
		return mode + "  " + options.Address + "。点“开始模拟”后才会发送位置。";
	}

	private async Task StartRun()
	{
		if (feed != null || startingFeed != null || portal != null || closing)
		{
			return;
		}
		if (regenerate)
		{
			NewCourse();
			regenerate = false;
		}
		previousRun.Visible = previousRun.Text.Length != 0;
		verification.Visible = true;
		externalOverride = false;
		phase = Phase.Connecting;
		UpdateRunButton();
		lastPortalReadbackUtc = DateTime.MinValue;
		UpdateView();
		bool previewWithoutFeed = false;
		NmeaFeed server = new NmeaFeed();
		try
		{
			server.Start();
		}
		catch (System.Net.Sockets.SocketException) when (!options.Enabled)
		{
			// A local NMEA client is optional for a visual preview.
			previewWithoutFeed = true;
		}
		catch (Exception ex)
		{
			server.Dispose();
			phase = Phase.PortFailed;
			UpdateRunButton();
			UpdateOutput();
			verification.ForeColor = AppTheme.Warning;
			verification.Text = "无法打开本机 GPS 输出端口 29471。";
			MessageBox.Show(this, "无法打开本机 GPS 输出端口 29471。\n" + ex.GetBaseException().Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}
		startingFeed = server;
		timer.Start();
		UpdateOutput();
		setup.Enabled = false;
		if (options.Enabled)
		{
			verification.ForeColor = Muted;
			verification.Text = "正在连接 " + options.Address + "，发送并回读本轮起点…";
			Exception startError = null;
			try
			{
				portal = new PortalSession(options.Address, options.User, options.Password, expectedPeer: options.PeerSha256);
				TrackFix first = lapFixes[0];
				await portal.StartAsync(first.Latitude, first.Longitude, CancellationToken.None);
				lastPortalReadbackUtc = DateTime.UtcNow;
			}
			catch (Exception ex2)
			{
				startError = ex2;
			}
			if (startError != null)
			{
				timer.Stop();
				server.Dispose();
				startingFeed = null;
				phase = Phase.StartFailed;
				UpdateOutput();
				verification.ForeColor = AppTheme.Warning;
				verification.Text = portal?.SavedPeerChanged == true
					? "设备门户证书已变化。请点“一键配置”重新核对并登录。"
					: "门户连接失败，请点“一键配置”检查。" + startError.Message;
				bool ok = await ReleasePortal();
				setup.Enabled = ok;
				if (!ok)
				{
					phase = Phase.RestorePending;
					UpdateOutput();
				}
				UpdateRunButton();
				return;
			}
		}
		regenerate = true;
		feed = server;
		startingFeed = null;
		phase = Phase.Running;
		elapsedBeforeResume = 0;
		autoPauseUsed = false;
		recognitionStartKm = WeChatPauseGuard.DrawStartKm();
		UpdateAutoPauseButton();
		if (options.Enabled) DistanceMessage(RecognitionThreshold() + " · 自动暂停未开启");
		samplingRequested = false;
		sampleResult.Text = options.Enabled ? "等待微信进入跑步页…" : previewWithoutFeed ? "正在预览路线。本机 GPS 输出端口不可用，仅显示示意图。" : "正在预览路线，只输出本机 NMEA 数据。";
		sampleResult.ForeColor = Muted;
		verification.ForeColor = Muted;
		verification.Text = (options.Enabled ? ("起点已确认，正在向 " + options.Address + " 发送轨迹。") : "正在预览，未向 Windows 发送位置。连接前先点“停止预览”。");
		UpdateRunButton();
		map.HasStarted = true;
		history.Clear();
		anchor = DateTime.UtcNow;
		clock.Restart();
		Publish(lapFixes[0]);
		if (options.Enabled)
		{
			StartReadback();
			BeginRefresh();
		}
		UpdateView();
	}

	private void StartReadback()
	{
		windowsConnection = new WindowsConnection(Nearest);
		windowsConnection.Start();
	}

	private void Publish(TrackFix fix)
	{
		DateTime dateTime = anchor.AddSeconds(fix.Seconds);
		feed.Publish(fix, dateTime);
		history.Add(new ReferenceFix(fix.Latitude, fix.Longitude, new DateTimeOffset(dateTime)));
		if (history.Count > 50)
		{
			history.RemoveAt(0);
		}
	}

	private async Task TickAt(double elapsedSeconds)
	{
		if (phase == Phase.Paused || phase == Phase.Stopping || closing) return;
		if (feed == null)
		{
			if (startingFeed != null)
			{
				UpdateOutput();
			}
			return;
		}
		long runSecond = (long)elapsedSeconds;
		if ((double)runSecond > lapFixes[current].Seconds)
		{
			while ((double)runSecond > lapFixes[lapFixes.Count - 1].Seconds)
			{
				lastLapSeconds = lapFixes.Count - 1;
				map.PreviousLap = lapFixes;
				lapFixes = stream.NextLap();
				map.Fixes = lapFixes;
				map.Current = 0;
			}
			current = (int)((double)runSecond - lapFixes[0].Seconds);
			TrackFix fix = lapFixes[current];
			Publish(fix);
			if (portal != null && pendingSend.IsCompleted)
			{
				PortalSession active = portal;
				pendingSend = active.SendAsync(fix.Latitude, fix.Longitude, CancellationToken.None);
				Exception sendError = null;
				try
				{
					await pendingSend;
				}
				catch (Exception ex)
				{
					sendError = ex;
				}
				if (sendError != null)
				{
					if (portal == active && feed != null)
					{
						string reason = active.SavedPeerChanged ? "门户证书已变化，请重新点“一键配置”核对。" : "发送中断。" + sendError.GetBaseException().Message;
						if (await StopRun(reason))
						{
							verification.ForeColor = AppTheme.Warning;
							verification.Visible = true;
							verification.Text = reason;
						}
					}
					return;
				}
				if (portal != active || feed == null)
				{
					return;
				}
				lastPortalReadbackUtc = DateTime.UtcNow;
				if (phase == Phase.Paused)
				{
					UpdateAutoPauseButton();
					return;
				}
				// After a pause, wait for the first new confirmed fix before
				// checking Windows so no stale samples count as a live connection.
				if (windowsConnection == null) StartReadback();
				sampler.PositionReady((long)fix.Seconds);
			}
		}
		UpdateView();
		CheckAutoPause();
	}

	private void UpdateAutoPauseButton()
	{
		bool armed = distanceGuard != null;
		bool resume = phase == Phase.Paused;
		autoPause.Enabled = options.Enabled && !closing && (resume
			? pendingSend.IsCompleted && pauseRequest == null
			: phase == Phase.Running && !autoPauseUsed);
		autoPause.Text = resume ? "继续模拟" : autoPauseUsed ? "本轮已自动暂停" :
			armed ? "自动暂停（开）" : "自动暂停（关）";
		AppTheme.StyleButton(autoPause, armed || resume);
	}

	private string RecognitionThreshold() => "本轮识别起点 " + recognitionStartKm.ToString("0.00", Inv) + " 公里";

	private void DistanceMessage(string message, bool warning = false)
	{
		distanceStatus.ForeColor = warning ? Alert : Teal;
		distanceStatus.Text = message;
		distanceStatus.Visible = message.Length != 0;
	}

	private void DisableAutoPause()
	{
		distanceGuard?.Interrupt();
		distanceGuard = null;
		missingCheckpointNotice = "";
		distanceRead?.Cancel();
		UpdateAutoPauseButton();
		DistanceMessage("");
	}

	private void ToggleAutoPause()
	{
		if (!autoPause.Enabled) return;
		if (phase == Phase.Paused)
		{
			ResumeRun();
			return;
		}
		if (distanceGuard != null)
		{
			DisableAutoPause();
			DistanceMessage(RecognitionThreshold() + " · 自动暂停未开启");
			return;
		}
		runGuard ??= new WeChatPauseGuard();
		distanceGuard = runGuard;
		nextDistanceRead = 0;
		UpdateAutoPauseButton();
		DistanceMessage(RecognitionThreshold() + "。估算到点后读取微信，全部达标才尝试长按暂停。");
		CheckAutoPause();
	}

	private async void CheckAutoPause()
	{
		var guard = distanceGuard;
		if (guard == null || distanceRead != null || closing || phase != Phase.Running ||
			clock.Elapsed.TotalSeconds < nextDistanceRead ||
			!WeChatPauseGuard.CanRead(EstimatedKilometres(lapFixes[current].DistanceMeters), recognitionStartKm))
			return;

		using var read = new CancellationTokenSource();
		distanceRead = read;
		double started = clock.Elapsed.TotalSeconds;
		if (nextDistanceRead == 0) DistanceMessage("正在识别微信里程，达标后尝试长按小程序“暂停”…");
		(IntPtr Window, double? Kilometres, string Message, int? RemainingPoints,
			string CheckpointMessage, string MissingIds, string CheckpointKey) result;
		try
		{
			result = await WeChatDistanceReader.ReadAsync(read.Token, guard.PointScope);
		}
		catch (Exception)
		{
			result = (IntPtr.Zero, null, "未读到微信里程，请保持小程序跑步页可见。", null, "", null, null);
		}
		finally
		{
			distanceRead = null;
		}
		// Turning the button off, stopping, or starting another run invalidates
		// even a successful read that was already queued on the UI thread.
		if (read.IsCancellationRequested || IsDisposed || Disposing || closing ||
			phase != Phase.Running || guard != distanceGuard) return;
		double now = clock.Elapsed.TotalSeconds;
		nextDistanceRead = now + 1.5;
		if (now - started > 5)
			result = (IntPtr.Zero, null, "微信里程读数已过期。", null, "", null, null);
		if (result.Window != IntPtr.Zero && !sampler.MatchesWindow(result.Window))
		{
			ApplyDistance(WeChatPauseGuard.Result.WindowChanged, null, "", "", null);
			return;
		}
		// Explicitly missing points can never constitute a complete reading.
		int? remaining = result.RemainingPoints;
		if (remaining == 0 && !string.IsNullOrWhiteSpace(result.MissingIds)) remaining = null;
		var decision = guard.Observe(result.Window, result.Kilometres, now, remaining, result.CheckpointKey);
		ApplyDistance(decision, result.Kilometres, result.Message, result.CheckpointMessage, result.MissingIds);
		if (decision == WeChatPauseGuard.Result.Pause)
			await PauseMiniProgram(result.Window, result.Kilometres.Value, result.CheckpointKey,
				(w, km, key, token) => WeChatDistanceReader.PauseAsync(w, km, key, token, guard.PointScope));
	}

	private void ApplyDistance(WeChatPauseGuard.Result result, double? km, string message, string points, string missingIds)
	{
		string reading = "微信里程 " + km.GetValueOrDefault().ToString("0.00", Inv) + " 公里";
		// Even a partial snapshot can contain an explicit missing point. Only
		// show points paired with a missing state in this snapshot. Carry the
		// warning across an unavailable reading while the user pauses manually.
		if (result == WeChatPauseGuard.Result.MissingPoints || result == WeChatPauseGuard.Result.UnknownPoints ||
			result == WeChatPauseGuard.Result.IncompleteSet || result == WeChatPauseGuard.Result.Unreadable)
		{
			if (!string.IsNullOrWhiteSpace(missingIds))
			{
				string missing = string.IsNullOrWhiteSpace(points) ? "未打卡点 " + missingIds : points;
				missingCheckpointNotice = missing + "。请在小程序中手动长按暂停，再继续跑步。" + Environment.NewLine;
			}
			else if (result != WeChatPauseGuard.Result.Unreadable || missingIds != null)
			{
				missingCheckpointNotice = "";
			}
		}
		switch (result)
		{
		case WeChatPauseGuard.Result.Unreadable:
			DistanceMessage(missingCheckpointNotice + (string.IsNullOrWhiteSpace(message) ? "未读到微信里程。" : message) +
				" 正在重试，模拟继续。", true);
			break;
		case WeChatPauseGuard.Result.UnknownPoints:
			DistanceMessage(missingCheckpointNotice + reading + "，未确认打卡状态。请核对小程序，暂不自动暂停。", true);
			break;
		case WeChatPauseGuard.Result.IncompleteSet:
			DistanceMessage(missingCheckpointNotice + reading + "，打卡点名单不完整或变化。请核对微信，暂不自动暂停。", true);
			break;
		case WeChatPauseGuard.Result.MissingPoints:
			DistanceMessage(missingCheckpointNotice + reading + " · 等待全部打卡", true);
			break;
		case WeChatPauseGuard.Result.Tracking:
			missingCheckpointNotice = "";
			DistanceMessage(reading + " · 已全部打卡，等待超过 5 公里");
			break;
		case WeChatPauseGuard.Result.Confirming:
			missingCheckpointNotice = "";
			DistanceMessage(reading + " · 已全部打卡，正在再次确认…");
			break;
		case WeChatPauseGuard.Result.Pause:
			PauseRun(reading);
			break;
		case WeChatPauseGuard.Result.TooLate:
		case WeChatPauseGuard.Result.WindowChanged:
		case WeChatPauseGuard.Result.Inconsistent:
			DisableAutoPause();
			string reason = result == WeChatPauseGuard.Result.TooLate ? "微信读数已达 6 公里" :
				result == WeChatPauseGuard.Result.WindowChanged ? "微信窗口已切换" : "微信里程变化异常";
			string warning = reason + "，自动暂停已关闭。模拟继续，请核对跑步页。";
			if (result != WeChatPauseGuard.Result.WindowChanged && !string.IsNullOrWhiteSpace(missingIds))
			{
				string missing = string.IsNullOrWhiteSpace(points) ? "未打卡点 " + missingIds : points;
				warning += Environment.NewLine + missing + "。请在小程序中手动长按暂停，再继续跑步。";
			}
			DistanceMessage(warning, true);
			break;
		}
	}

	private void PauseRun(string reading)
	{
		phase = Phase.Paused;
		timer.Stop();
		clock.Stop();
		autoPauseUsed = true;
		DisableAutoPause();
		sampler.Stop();
		windowsConnection?.Dispose();
		windowsConnection = null;
		UpdateRunButton();
		DistanceMessage(reading + " · 模拟已自动暂停");
		verification.Text = "暂停期间保留定位覆盖。点“停止并恢复定位”可结束本轮。";
		sampleResult.Text = "已停止刷新，正在核对微信跑步页并尝试长按“暂停”…";
		UpdateView();
	}

	private async Task PauseMiniProgram(IntPtr window, double triggerKm, string checkpointKey,
		Func<IntPtr, double, string, CancellationToken, Task<(bool Confirmed, string Message)>> pause)
	{
		if (pauseRequest != null || closing || phase != Phase.Paused) return;
		using var request = new CancellationTokenSource();
		pauseRequest = request;
		(bool Confirmed, string Message) result;
		UpdateAutoPauseButton();
		try
		{
			result = await pause(window, triggerKm, checkpointKey, request.Token);
		}
		catch (Exception)
		{
			result = (false, "未确认微信小程序已暂停。");
		}
		finally
		{
			if (pauseRequest == request)
			{
				pauseRequest = null;
				if (!closing && !IsDisposed && !Disposing) UpdateAutoPauseButton();
			}
		}
		if (request.IsCancellationRequested || closing || IsDisposed || Disposing || phase != Phase.Paused) return;
		if (!result.Confirmed)
			DistanceMessage(distanceStatus.Text + "，微信未确认暂停，请手动核对。", true);
		sampleResult.ForeColor = result.Confirmed ? Teal : Alert;
		sampleResult.Text = result.Confirmed ? "已确认微信小程序暂停。继续时请在小程序内另行操作。" :
			result.Message + " 请手动核对微信是否已暂停，不会自动重试。";
	}

	private void ResumeRun()
	{
		if (phase != Phase.Paused || closing || feed == null || !pendingSend.IsCompleted || pauseRequest != null) return;
		// Restart the stopwatch at the last displayed fix, not at wall-clock
		// time, so a long pause never advances the track on the next tick.
		elapsedBeforeResume = lapFixes[current].Seconds;
		anchor = DateTime.UtcNow.AddSeconds(-elapsedBeforeResume);
		history.Clear();
		phase = Phase.Running;
		UpdateRunButton();
		UpdateAutoPauseButton();
		verification.Text = "已继续模拟，本轮不再自动暂停。";
		sampleResult.ForeColor = Muted;
		sampleResult.Text = "请在小程序中手动继续跑步。恢复计时后将自动刷新。";
		DistanceMessage("");
		clock.Restart();
		timer.Start();
		BeginRefresh();
		UpdateView();
	}

	private void Shutdown()
	{
		// Detach before cancellation so a late callback cannot block a new run.
		var pendingPause = pauseRequest;
		pauseRequest = null;
		pendingPause?.Cancel();
		autoPauseUsed = false;
		DisableAutoPause();
		runGuard = null;
		timer.Stop();
		clock.Stop();
		if (windowsConnection != null)
		{
			windowsConnection.Dispose();
			windowsConnection = null;
		}
		sampler.Stop();
		if (feed != null)
		{
			feed.Dispose();
			feed = null;
		}
	}

	private Task<bool> StopRun(string reason = null)
	{
		if (pendingStop != null && !pendingStop.IsCompleted)
		{
			return pendingStop;
		}
		pendingStop = StopCore(reason);
		return pendingStop;
	}

	private async Task<bool> ReleasePortal()
	{
		if (portal == null)
		{
			return true;
		}
		try
		{
			try
			{
				await pendingSend;
			}
			catch (Exception)
			{
			}
			await portal.StopAsync();
			externalOverride = portal.ExternalOverride;
			portal.Dispose();
			portal = null;
			return true;
		}
		catch (Exception ex2)
		{
			verification.ForeColor = AppTheme.Warning;
			verification.Visible = true;
			verification.Text = "未确认恢复系统定位。请点“重试恢复”，或在 " + options.Address + " 的 Location 页检查 Override。" + ex2.Message;
			return false;
		}
	}

	private async Task<bool> StopCore(string reason)
	{
		if (feed != null)
		{
			TrackFix trackFix = lapFixes[current];
			previousRun.Text = string.Format(Inv, "上轮估算 {0:F2} 公里 · {1} · {2}", EstimatedKilometres(trackFix.DistanceMeters), DurationText((long)trackFix.Seconds), reason ?? "手动停止");
			previousRun.Visible = false;
		}
		phase = Phase.Stopping;
		Shutdown();
		UpdateRunButton();
		UpdateOutput();
		bool ok = await ReleasePortal();
		setup.Enabled = ok;
		if (!ok)
		{
			phase = Phase.RestorePending;
		}
		else if (reason != null)
		{
			phase = Phase.SendFailed;
		}
		else
		{
			phase = Phase.Stopped;
		}
		UpdateRunButton();
		UpdateView();
		previousRun.Visible = previousRun.Text.Length != 0;
		if (ok)
		{
			verification.Visible = options.Enabled;
			verification.ForeColor = Teal;
			verification.Text = externalOverride ? "坐标已由其他会话更改。本轮已停止，保留其他会话的定位覆盖。" :
				options.Enabled ? "已停止发送，已确认本轮定位覆盖结束。" : "预览已结束。";
		}
		// Stopping an already paused sampler raises no second Changed event.
		// Never leave a previous "checking WeChat" message on a stopped run.
		sampleResult.ForeColor = Muted;
		sampleResult.Text = !options.Enabled ? "已停止预览，未更改 Windows 定位。" :
			samplingRequested ? "已停止刷新 · 共刷新 " + sampler.ClickCount + " 次" : "本轮没有刷新小程序。";
		return ok;
	}

	private async void ClosingWindow(object sender, FormClosingEventArgs e)
	{
		if (allowClose || (portal == null && pendingStart.IsCompleted))
		{
			return;
		}
		e.Cancel = true;
		if (!closing)
		{
			closing = true;
			sampler.Stop();
			await pendingStart;
			if (!(await StopRun()) && MessageBox.Show(this, "设备门户未确认关闭位置覆盖。仍要退出吗？可在设备门户的 Location 页面手动关闭 Override。", "系统定位恢复未确认", MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation) != DialogResult.Yes)
			{
				closing = false;
				UpdateRunButton();
				return;
			}
			allowClose = true;
			BeginInvoke(new Action(base.Close));
		}
	}

	private ReferenceFix Nearest(DateTimeOffset utc)
	{
		ReferenceFix result = null;
		double num = double.PositiveInfinity;
		foreach (ReferenceFix item in history)
		{
			double num2 = Math.Abs((item.Utc - utc).TotalSeconds);
			if (num2 < num)
			{
				num = num2;
				result = item;
			}
		}
		return result;
	}

	private void BeginRefresh()
	{
		if (phase != Phase.Running || !options.Enabled || feed == null || portal == null ||
			closing || pauseRequest != null || sampler.Running) return;
		samplingRequested = startRefresh();
	}

	private void SamplerChanged()
	{
		sampleResult.ForeColor = (sampler.Running ? Teal : Muted);
		sampleResult.Text = sampler.Status;
	}

	private static string PaceText(double secondsPerKilometre)
	{
		int num = (int)Math.Round(secondsPerKilometre);
		return string.Format(Inv, "{0}′{1:00}″", num / 60, num % 60);
	}

	private void UpdateOutput()
	{
		bool flag = phase == Phase.Running && windowsConnection != null && windowsConnection.Connected;
		systemStatus.Text = (flag ? "Windows 已读到模拟位置" : ((phase == Phase.Running) ? "正在等待 Windows 定位读数" : "Windows 定位检测未启动"));
		systemStatus.ForeColor = (flag ? Teal : Ink);
		string text;
		if (!options.Enabled)
		{
			systemStatus.Text = phase == Phase.Running ? "正在预览路线" : "只看路线";
			text = "未连接，预览不会改变系统定位";
		}
		else
		{
			switch (phase)
			{
			case Phase.Paused:
				systemStatus.Text = "模拟已暂停，尚未恢复系统定位";
				text = "结束模拟后才会恢复定位";
				break;
			case Phase.Connecting:
				text = "正在连接，等待首点回读";
				break;
			case Phase.Running:
			{
				string text2 = lastPortalReadbackUtc.ToLocalTime().ToString("HH:mm:ss", Inv);
				text = ((!pendingSend.IsCompleted || (DateTime.UtcNow - lastPortalReadbackUtc).TotalSeconds > 3.0) ? ("等待回读 · 上次 " + text2) : ("最近回读 " + text2));
				if (portal.ReconnectCount > 0)
				{
					object obj = text;
					text = string.Concat(obj, " · 已恢复连接 ", portal.ReconnectCount, " 次");
				}
				break;
			}
			case Phase.Stopping:
				text = "正在结束会话";
				break;
			case Phase.RestorePending:
				text = "系统定位恢复待确认";
				break;
			case Phase.PortFailed:
				text = "本轮未连接";
				break;
			case Phase.StartFailed:
				text = "连接失败，本轮未开始";
				break;
			case Phase.SendFailed:
				text = "发送中断，本轮已停止";
				break;
			case Phase.Stopped:
				text = externalOverride ? "其他会话仍在使用，已保留其定位覆盖" : "已停止发送";
				break;
			default:
				text = options.NeedsLogin ? "等待登录" : "已配置，开始模拟时连接";
				break;
			}
		}
		output.Text = "设备门户  " + text;
	}

	private static double EstimatedKilometres(double coordinateMetres)
	{
		return coordinateMetres / 545.0;
	}

	private static string DurationText(long seconds)
	{
		if (seconds >= 3600)
		{
			return string.Format(Inv, "{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
		}
		return string.Format(Inv, "{0:00}:{1:00}", seconds / 60, seconds % 60);
	}

	private void UpdateView()
	{
		TrackFix trackFix = lapFixes[current];
		double num = EstimatedKilometres(trackFix.DistanceMeters);
		distance.Text = num.ToString("0.00", Inv) + " 公里";
		pace.Text = (map.HasStarted ? PaceText(545.0 / trackFix.SpeedMps) : "—");
		averagePace.Text = ((num > 0.0) ? PaceText(trackFix.Seconds / num) : "—");
		int num2 = ((current == lapFixes.Count - 1) ? current : lastLapSeconds);
		if (num2 > 0)
		{
			previousLapTime.Text = string.Format(Inv, "{0}:{1:00}", num2 / 60, num2 % 60);
		}
		else
		{
			previousLapTime.Text = "—";
		}
		elapsed.Text = DurationText((long)trackFix.Seconds);
		lap.Text = (map.HasStarted ? ("第 " + trackFix.Lap + " 圈") : "待开始");
		coords.Text = string.Format(Inv, "模拟 GPS    {0:F6}° N    {1:F6}° E", trackFix.Latitude, trackFix.Longitude);
		UpdateOutput();
		if (map.Current != current || current == 0)
		{
			map.Current = current;
			map.Invalidate();
		}
	}
}
