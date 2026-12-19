using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BinhaiRun;

internal sealed class PortalSetupDialog : Form
{
	private enum SourceKind
	{
		Bundled,
		Online,
		Folder,
		Iso
	}

	private enum Operation
	{
		Idle,
		Inspect,
		Prepare,
		Configure
	}

	private sealed class Choice
	{
		internal readonly SourceKind Kind;

		private readonly string text;

		internal Choice(SourceKind kind, string text)
		{
			Kind = kind;
			this.text = text;
		}

		public override string ToString()
		{
			return text;
		}
	}

	private readonly ComboBox sources = new ComboBox();

	private readonly TextBox path = new TextBox();

	private readonly TextBox result = new TextBox();

	private readonly Label description;

	private readonly Label state;

	private readonly TableLayoutPanel location;

	private readonly Button inspect;

	private readonly Button fetch;

	private readonly Button configure;

	private readonly Button cancel;

	private readonly Button close;

	private readonly Button copy;

	private readonly Button browse;

	private readonly Button checkPath;

	private readonly Button settings;

	private readonly string compatibility;

	private readonly string[] paths = new string[4];

	private SourceKind selected;

	private Operation operation;

	private CancellationTokenSource active;

	private bool closing;

	private bool closeAfterCancel;

	internal PortalSetupReport LastReport { get; private set; }

	internal string ReturnText { get; private set; }

	internal PortalSetupDialog()
	{
		SuspendLayout();
		Text = "从镜像拉取并配置 · Windows 设备门户";
		Font = new Font("Microsoft YaHei UI", 9.5f);
		BackColor = Color.White;
		base.StartPosition = FormStartPosition.CenterParent;
		base.ClientSize = new Size(708, 484);
		MinimumSize = new Size(538, 398);
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(14, 10, 14, 10),
			ColumnCount = 1,
			RowCount = 8
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		for (int i = 0; i < tableLayoutPanel.RowCount; i++)
		{
			tableLayoutPanel.RowStyles.Add((i == 5) ? new RowStyle(SizeType.Percent, 100f) : new RowStyle(SizeType.AutoSize));
		}
		base.Controls.Add(tableLayoutPanel);
		TableLayoutPanel tableLayoutPanel2 = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			ColumnCount = 2,
			Margin = Padding.Empty
		};
		tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tableLayoutPanel2.Controls.Add(LabelFor("组件来源"), 0, 0);
		sources.DropDownStyle = ComboBoxStyle.DropDownList;
		sources.Dock = DockStyle.Fill;
		sources.AccessibleName = "组件来源";
		tableLayoutPanel2.Controls.Add(sources, 1, 0);
		tableLayoutPanel.Controls.Add(tableLayoutPanel2, 0, 0);
		description = LabelFor("");
		description.Dock = DockStyle.Fill;
		tableLayoutPanel.Controls.Add(description, 0, 1);
		location = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			AutoSize = true,
			ColumnCount = 3,
			Margin = Padding.Empty
		};
		location.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		location.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		path.Dock = DockStyle.Fill;
		path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
		path.AccessibleName = "本地或共享来源路径";
		browse = Command("浏览…", Browse);
		checkPath = Command("检查路径", async delegate
		{
			await Execute(apply: false, pathOnly: true);
		});
		location.Controls.Add(path, 0, 0);
		location.Controls.Add(browse, 1, 0);
		location.Controls.Add(checkPath, 2, 0);
		tableLayoutPanel.Controls.Add(location, 0, 2);
		fetch = Command("仅获取组件", async delegate
		{
			await Execute(apply: false, pathOnly: false);
		});
		configure = Command("获取并自动配置", async delegate
		{
			await Execute(apply: true, pathOnly: false);
		});
		inspect = Command("重新检测", async delegate
		{
			await Inspect();
		});
		settings = Command("Windows 开发者设置", OpenSettings);
		tableLayoutPanel.Controls.Add(Buttons(fetch, configure, inspect, settings), 0, 3);
		state = LabelFor("等待检测");
		state.Font = new Font(Font, FontStyle.Bold);
		state.Dock = DockStyle.Fill;
		tableLayoutPanel.Controls.Add(state, 0, 4);
		result.Multiline = true;
		result.ReadOnly = true;
		result.ScrollBars = ScrollBars.Vertical;
		result.WordWrap = true;
		result.Dock = DockStyle.Fill;
		result.BackColor = Color.White;
		result.AccessibleName = "检测与配置结果";
		tableLayoutPanel.Controls.Add(result, 0, 5);
		Label label = LabelFor("自动配置需要更改系统时，Windows 会请求管理员权限。新装组件后请先保存工作并重启电脑，再回 Windows 设置开启设备门户。");
		label.Dock = DockStyle.Fill;
		tableLayoutPanel.Controls.Add(label, 0, 6);
		copy = Command("复制结果", Copy);
		cancel = Command("取消获取", CancelPrepare);
		close = Command("返回设备门户设置", base.Close);
		tableLayoutPanel.Controls.Add(Buttons(copy, cancel, close), 0, 7);
		if (PortalFodSource.TryGetOfficialMedia(out var text))
		{
			sources.Items.Add(new Choice(SourceKind.Bundled, "内置离线组件"));
			sources.Items.Add(new Choice(SourceKind.Online, "Windows 在线镜像（微软官方）"));
		}
		compatibility = text;
		sources.Items.Add(new Choice(SourceKind.Folder, "本地或共享 FoD 目录"));
		sources.Items.Add(new Choice(SourceKind.Iso, "ISO 镜像"));
		sources.SelectedIndexChanged += delegate
		{
			paths[(int)selected] = path.Text;
			selected = ((Choice)sources.SelectedItem).Kind;
			path.Text = paths[(int)selected] ?? "";
			UpdateSource();
		};
		sources.SelectedIndex = 0;
		base.Shown += async delegate
		{
			await Inspect();
		};
		base.FormClosing += OnClosing;
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		ResumeLayout(performLayout: true);
	}

	protected override void OnLoad(EventArgs e)
	{
		Size size = Screen.FromControl(base.Owner ?? this).WorkingArea.Size;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, size.Width), Math.Min(MinimumSize.Height, size.Height));
		base.Size = new Size(Math.Min(base.Width, size.Width), Math.Min(base.Height, size.Height));
		base.OnLoad(e);
	}

	private static Label LabelFor(string text)
	{
		Label label = new Label();
		label.Text = text;
		label.AutoSize = true;
		label.UseMnemonic = false;
		label.TextAlign = ContentAlignment.MiddleLeft;
		label.Margin = new Padding(3, 5, 6, 5);
		label.Anchor = AnchorStyles.Left;
		return label;
	}

	private static Button Command(string text, Action action)
	{
		Button button = new Button();
		button.Text = text;
		button.AutoSize = true;
		button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		button.Padding = new Padding(6, 2, 6, 2);
		button.Margin = new Padding(3, 3, 5, 3);
		button.UseVisualStyleBackColor = true;
		Button button2 = button;
		button2.Click += delegate
		{
			action();
		};
		return button2;
	}

	private static Control Buttons(params Button[] children)
	{
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel();
		flowLayoutPanel.Dock = DockStyle.Fill;
		flowLayoutPanel.Margin = Padding.Empty;
		flowLayoutPanel.AutoSize = true;
		flowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		flowLayoutPanel.WrapContents = true;
		FlowLayoutPanel flowLayoutPanel2 = flowLayoutPanel;
		flowLayoutPanel2.Controls.AddRange(children);
		return flowLayoutPanel2;
	}

	private void UpdateSource()
	{
		location.Visible = selected == SourceKind.Folder || selected == SourceKind.Iso;
		switch (selected)
		{
		case SourceKind.Bundled:
			description.Text = compatibility + "。从此程序提取并核对 SHA-256，无需联网。";
			break;
		case SourceKind.Online:
			description.Text = compatibility + "。从微软 HTTPS 镜像获取所需区段，已有缓存会先核对 SHA-256。";
			break;
		case SourceKind.Folder:
			description.Text = "选择匹配本机 Windows 的语言和可选功能目录，可填写共享路径或已挂载的镜像盘符。";
			break;
		default:
			description.Text = "选择匹配本机 Windows 的语言和可选功能 ISO，可填写本地或共享文件路径。";
			break;
		}
		if (sources.Items.Count == 2)
		{
			Label label = description;
			label.Text = label.Text + Environment.NewLine + compatibility;
		}
		RefreshButtons();
	}

	private void RefreshButtons()
	{
		bool flag = operation == Operation.Idle;
		ComboBox comboBox = sources;
		TextBox textBox = path;
		Button button = browse;
		bool flag2 = (checkPath.Enabled = flag);
		bool flag4 = (button.Enabled = flag2);
		bool enabled = (textBox.Enabled = flag4);
		comboBox.Enabled = enabled;
		Button button2 = fetch;
		Button button3 = configure;
		bool flag7 = (inspect.Enabled = flag);
		bool enabled2 = (button3.Enabled = flag7);
		button2.Enabled = enabled2;
		cancel.Enabled = operation == Operation.Prepare && active != null && !active.IsCancellationRequested;
		close.Enabled = operation != Operation.Configure;
		copy.Enabled = result.TextLength != 0;
		settings.Enabled = flag;
	}

	private void ShowText(string title, string detail)
	{
		if (!closing && !base.IsDisposed)
		{
			state.Text = title;
			result.Text = detail ?? "";
			result.Select(0, 0);
			result.ScrollToCaret();
			ReturnText = result.Text;
			RefreshButtons();
		}
	}

	private void ShowReport(PortalSetupReport report)
	{
		if (!closing && !base.IsDisposed)
		{
			LastReport = report;
			if (report.Status == "RestartRequired" || report.RestartRequired)
			{
				ShowText("请重启电脑", report.Describe());
			}
			else
			{
				ShowText(report.Stage, report.Describe());
			}
		}
	}

	private void Browse()
	{
		try
		{
			if (selected == SourceKind.Folder)
			{
				FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog();
				folderBrowserDialog.Description = "选择 FoD 目录或已挂载的镜像";
				folderBrowserDialog.ShowNewFolderButton = false;
				using FolderBrowserDialog folderBrowserDialog2 = folderBrowserDialog;
				if (folderBrowserDialog2.ShowDialog(this) == DialogResult.OK)
				{
					path.Text = folderBrowserDialog2.SelectedPath;
				}
				return;
			}
			OpenFileDialog openFileDialog = new OpenFileDialog();
			openFileDialog.Title = "选择 Windows 语言和可选功能 ISO";
			openFileDialog.Filter = "Windows ISO 镜像 (*.iso)|*.iso";
			openFileDialog.CheckFileExists = true;
			using OpenFileDialog openFileDialog2 = openFileDialog;
			if (openFileDialog2.ShowDialog(this) == DialogResult.OK)
			{
				path.Text = openFileDialog2.FileName;
			}
		}
		catch (Exception ex)
		{
			ShowText("选择来源失败", ex.GetBaseException().Message);
		}
	}

	private void OpenSettings()
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo("ms-settings:developers");
			processStartInfo.UseShellExecute = true;
			Process.Start(processStartInfo);
		}
		catch (Exception ex)
		{
			ShowText("打开 Windows 开发者设置失败", ex.GetBaseException().Message);
		}
	}

	private void Copy()
	{
		try
		{
			if (result.TextLength != 0)
			{
				Clipboard.SetText(result.Text);
				state.Text = "结果已复制";
			}
		}
		catch (Exception ex)
		{
			state.Text = "复制失败。" + ex.GetBaseException().Message;
		}
	}

	private async Task Inspect()
	{
		if (operation != Operation.Idle)
		{
			return;
		}
		LastReport = null;
		operation = Operation.Inspect;
		ShowText("检测系统", "正在读取本机组件、设备门户服务和 HTTPS 端口…");
		try
		{
			int num = default(int);
			_ = num;
			_ = 0;
			try
			{
				ShowReport(await PortalSetupRunner.InspectAsync());
			}
			catch (Exception ex)
			{
				ShowText("系统检测失败", ex.GetBaseException().Message);
			}
		}
		finally
		{
			EndOperation();
		}
	}

	private async Task Execute(bool apply, bool pathOnly)
	{
		if (operation != Operation.Idle)
		{
			return;
		}
		try
		{
			if (!apply)
			{
				ShowText(detail: string.Concat(str2: await PrepareSource(), str0: (selected == SourceKind.Iso) ? "已核对 ISO 文件可读及介质格式。自动配置时将只读挂载，核对 Windows 组件、架构和适用性。" : ((selected == SourceKind.Folder) ? "已在目录中找到可读取的开发者组件 CAB。安装前将由 Windows 核对架构和适用性。" : "开发者模式组件包已核对 SHA-256。"), str1: Environment.NewLine), title: pathOnly ? "来源路径已检查" : "组件来源已准备");
				return;
			}
			LastReport = null;
			operation = Operation.Inspect;
			ShowText("检查配置条件", "正在复核本机状态…");
			PortalSetupReport current = await PortalSetupRunner.InspectAsync();
			if (closing || base.IsDisposed)
			{
				return;
			}
			ShowReport(current);
			if (current.Status == "NeedsAdmin")
			{
				if (string.Equals(current.CapabilityState, "Unknown", StringComparison.OrdinalIgnoreCase))
				{
					string chosen = await PrepareSource();
					if (!closing && !base.IsDisposed)
					{
						await Configure(chosen);
					}
					return;
				}
				current = await Configure("");
				if (closing || base.IsDisposed)
				{
					return;
				}
			}
			if (!(current.Status != "NeedsSource"))
			{
				string files = await PrepareSource();
				if (!closing && !base.IsDisposed)
				{
					await Configure(files);
				}
			}
		}
		catch (OperationCanceledException)
		{
			ShowText("操作已取消", "可重新选择来源或重新检测本机状态。");
		}
		catch (Exception ex2)
		{
			ShowText("操作失败", ex2.GetBaseException().Message);
		}
		finally
		{
			EndOperation();
		}
	}

	private async Task<PortalSetupReport> Configure(string source)
	{
		operation = Operation.Configure;
		Stopwatch elapsed = Stopwatch.StartNew();
		ShowText("等待授权或系统处理 · 已等待 00:00", "如果 Windows 显示管理员提示，请先完成授权。安装组件可能需要数分钟，请保留本窗口等待 Windows 返回结果。");
		using System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer
		{
			Interval = 1000
		};
		timer.Tick += delegate
		{
			if (!closing && !base.IsDisposed)
			{
				TimeSpan elapsed2 = elapsed.Elapsed;
				state.Text = $"等待授权或系统处理 · 已等待 {(long)elapsed2.TotalMinutes:00}:{elapsed2.Seconds:00}";
			}
		};
		timer.Start();
		PortalSetupReport report;
		try
		{
			report = await PortalSetupRunner.ConfigureAsync(source);
		}
		finally
		{
			timer.Stop();
		}
		ShowReport(report);
		return report;
	}

	private async Task<string> PrepareSource()
	{
		operation = Operation.Prepare;
		CancellationTokenSource preparing = new CancellationTokenSource();
		try
		{
			active = preparing;
			ShowText("准备组件来源", "正在检查所选来源…");
			try
			{
				Action<string> progress = delegate(string value)
				{
					if (active == preparing && !preparing.IsCancellationRequested && !base.IsDisposed)
					{
						state.Text = value;
					}
				};
				string ready;
				if (selected == SourceKind.Bundled || selected == SourceKind.Online)
				{
					string text = ((selected == SourceKind.Bundled) ? (await PortalFodSource.PrepareBundledAsync(progress, preparing.Token)) : (await PortalFodSource.PrepareOfficialAsync(progress, preparing.Token)));
					ready = text;
				}
				else
				{
					string picked = path.Text.Trim();
					bool iso = selected == SourceKind.Iso;
					Task<string> validation = Task.Run(() => CheckLocalSource(picked, iso), preparing.Token);
					Task canceled = Task.Delay(-1, preparing.Token);
					if (await Task.WhenAny(validation, canceled) != validation)
					{
						ObserveFault(validation);
						preparing.Token.ThrowIfCancellationRequested();
					}
					ready = await validation;
				}
				preparing.Token.ThrowIfCancellationRequested();
				return ready;
			}
			finally
			{
				active = null;
			}
		}
		finally
		{
			if (preparing != null)
			{
				((IDisposable)preparing).Dispose();
			}
		}
	}

	private static void ObserveFault(Task task)
	{
		task.ContinueWith(delegate(Task t)
		{
			_ = t.Exception;
		}, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
	}

	private static string CheckLocalSource(string input, bool iso)
	{
		if (string.IsNullOrWhiteSpace(input) || !Path.IsPathRooted(input))
		{
			throw new IOException("请输入完整的本地或共享路径，也可以点「浏览…」选择。");
		}
		string fullPath = Path.GetFullPath(input);
		if (iso)
		{
			if (!Path.GetExtension(fullPath).Equals(".iso", StringComparison.OrdinalIgnoreCase))
			{
				throw new IOException("请选择 Windows 语言和可选功能 ISO 文件。");
			}
			using (FileStream fileStream = File.OpenRead(fullPath))
			{
				for (int i = 16; i < 32 && fileStream.Length >= 2048L * (long)i + 6; i++)
				{
					fileStream.Position = 2048L * (long)i + 1;
					byte[] array = new byte[5];
					if (fileStream.Read(array, 0, array.Length) == array.Length)
					{
						switch (Encoding.ASCII.GetString(array))
						{
						case "CD001":
						case "BEA01":
						case "NSR02":
						case "NSR03":
							return fullPath;
						}
						continue;
					}
					break;
				}
			}
			throw new InvalidDataException("未识别出可读的 ISO/UDF 镜像。请选择 Windows 语言和可选功能介质。");
		}
		if (!Directory.Exists(fullPath))
		{
			throw new DirectoryNotFoundException("找不到可访问的目录。" + Environment.NewLine + fullPath);
		}
		string[] array2 = new string[2]
		{
			Path.Combine(fullPath, "LanguagesAndOptionalFeatures"),
			fullPath
		};
		foreach (string text in array2)
		{
			if (!Directory.Exists(text))
			{
				continue;
			}
			foreach (string item in Directory.EnumerateFiles(text, "Microsoft-OneCore-DeveloperMode-Desktop-Package~31bf3856ad364e35~*~~.cab"))
			{
				using FileStream fileStream2 = File.OpenRead(item);
				if (fileStream2.ReadByte() == 77 && fileStream2.ReadByte() == 83 && fileStream2.ReadByte() == 67 && fileStream2.ReadByte() == 70)
				{
					return text;
				}
			}
		}
		throw new FileNotFoundException("此目录及其 LanguagesAndOptionalFeatures 子目录中未找到有效的开发者模式 CAB。" + Environment.NewLine + fullPath);
	}

	private void EndOperation()
	{
		operation = Operation.Idle;
		if (!closing && !base.IsDisposed)
		{
			RefreshButtons();
			if (closeAfterCancel)
			{
				Close();
			}
		}
	}

	private void CancelPrepare()
	{
		if (active != null)
		{
			active.Cancel();
			state.Text = "正在取消获取…";
			RefreshButtons();
		}
	}

	private void OnClosing(object sender, FormClosingEventArgs e)
	{
		if (operation == Operation.Configure)
		{
			e.Cancel = true;
			state.Text = "Windows 配置完成后即可关闭";
			return;
		}
		if (operation == Operation.Prepare && active != null)
		{
			e.Cancel = true;
			closeAfterCancel = true;
			CancelPrepare();
			return;
		}
		if (operation == Operation.Inspect && LastReport == null)
		{
			ReturnText = "来源窗口已关闭，系统检测尚未完成。";
		}
		closing = true;
	}
}
