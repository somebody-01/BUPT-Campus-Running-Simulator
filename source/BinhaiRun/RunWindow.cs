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
		startRefresh = () => sampler.Start(out _);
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
		courseSummary = Line("", 10f, bold: true, Muted, 32);
		start = Action("开始模拟", primary: true);
		start.Name = "RunToggle";
		start.Font = Face(11.5f, bold: true);
		start.Dock = DockStyle.Top;
		start.Height = 50;
		start.Click += async delegate
		{
			if (closing || phase == Phase.Connecting || phase == Phase.Stopping) return;
			if (phase == Phase.Running || phase == Phase.RestorePending)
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
			courseSummary,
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
			int occupied = configRow.Height + courseSummary.Height + coords.Height +
				start.Height + sampleResult.Height + statusPanel.Height;
			if (verification.Visible || !Visible) occupied += verification.Height;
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
			await TickAt(clock.Elapsed.TotalSeconds);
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
			!options.Enabled ? "点“只看路线”开始预览，再点“停止预览”结束。" :
			"先点“开始模拟”，再到微信「校园乐跑」点“开始乐跑”。\r\n识别到“长按暂停”后，模拟器会自动刷新小程序。";
	}

	private void UpdateRunButton()
	{
		bool active = phase == Phase.Running;
		bool retry = phase == Phase.RestorePending;
		start.Enabled = !closing && phase != Phase.Connecting && phase != Phase.Stopping;
		start.Text = phase switch
		{
			Phase.Connecting => "正在启动…",
			Phase.Stopping => options.Enabled ? "正在恢复定位…" : "正在停止预览…",
			Phase.RestorePending => "重试恢复",
			Phase.Running => options.Enabled ? "停止并恢复定位" : "停止预览",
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
		samplingRequested = false;
		sampleResult.Text = options.Enabled ? "等待微信开始跑步。请在“校园乐跑”里点“开始乐跑”。" : previewWithoutFeed ? "正在预览路线。本机 GPS 输出端口不可用，仅显示示意图。" : "正在预览路线，只输出本机 NMEA 数据。";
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
		if (phase == Phase.Stopping || closing) return;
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
				sampler.PositionReady((long)fix.Seconds);
			}
		}
		UpdateView();
	}

	private void Shutdown()
	{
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
			closing || sampler.Running) return;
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
