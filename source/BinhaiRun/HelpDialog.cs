using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BinhaiRun;

internal sealed class HelpDialog : Form
{
	private const string DeveloperGuide = "https://learn.microsoft.com/zh-cn/windows/advanced-settings/developer-mode";

	private const string PortalGuide = "https://learn.microsoft.com/zh-cn/windows/advanced-settings/device-portal-desktop";

	private const string ReleasesUrl = "https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases";

	// OwnerDrawFixed only paints the labels. Paint the strip and page frame too,
	// keeping the native tab layout, keyboard navigation and accessibility.
	private sealed class TopicTabs : TabControl
	{
		internal TopicTabs()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
				ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			SelectedIndexChanged += delegate { Invalidate(); };
			GotFocus += delegate { Invalidate(); };
			LostFocus += delegate { Invalidate(); };
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			e.Graphics.Clear(AppTheme.Canvas);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			var g = e.Graphics;
			int gap = Math.Max(1, (DeviceDpi + 48) / 96);
			using var panel = new SolidBrush(AppTheme.Panel);
			using var active = new SolidBrush(AppTheme.Accent);
			using var inactive = new SolidBrush(AppTheme.Surface);
			g.FillRectangle(panel, 0, DisplayRectangle.Top - gap * 2, ClientSize.Width, ClientSize.Height);
			for (int i = 0; i < TabCount; i++)
			{
				bool selected = i == SelectedIndex;
				Rectangle bounds = GetTabRect(i);
				bounds.Inflate(-gap, -gap);
				g.FillRectangle(selected ? active : inactive, bounds);
				TextRenderer.DrawText(g, TabPages[i].Text, Font, bounds, selected ? AppTheme.OnAccent : AppTheme.Text,
					TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
					TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
				if (selected && Focused && ShowFocusCues)
					ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -gap * 2, -gap * 2), AppTheme.OnAccent, AppTheme.Accent);
			}
			base.OnPaint(e);
		}
	}

	private readonly TabControl topics;

	private readonly TabPage initialSetup;

	private readonly Button tutorial;

	private readonly Button portalSettings;

	private readonly Button copy;

	internal event Action OpenPortalSettingsRequested;

	public HelpDialog()
	{
		SuspendLayout();
		Text = "使用说明 · 北邮校园跑模拟器";
		Font = new Font("Microsoft YaHei UI", 10.5f);
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		base.ClientSize = new Size(732, 580);
		MinimumSize = new Size(460, 330);
		base.StartPosition = FormStartPosition.CenterParent;
		base.ShowInTaskbar = false;
		base.MinimizeBox = false;
		AppTheme.ApplyWindow(this);
		base.Padding = new Padding(12);
		base.KeyPreview = true;
		KeyEventHandler value = delegate(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Escape)
			{
				e.SuppressKeyPress = true;
				Close();
			}
		};
		base.KeyDown += value;
		topics = new TopicTabs
		{
			Dock = DockStyle.Fill,
			Padding = new Point(Font.Height / 2, Font.Height / 3),
			Multiline = true,
			AccessibleName = "说明主题"
		};
		base.Controls.Add(topics);
		FlowLayoutPanel flowLayoutPanel = Flow();
		flowLayoutPanel.Padding = new Padding(0, 6, 0, 0);
		flowLayoutPanel.Dock = DockStyle.Bottom;
		tutorial = Command("查看配置步骤", ShowInitialSetup);
		portalSettings = Command("一键配置", delegate
		{
			this.OpenPortalSettingsRequested?.Invoke();
		}, primary: true);
		flowLayoutPanel.Controls.Add(tutorial);
		flowLayoutPanel.Controls.Add(portalSettings);
		copy = Command("复制本页", CopyTopic);
		flowLayoutPanel.Controls.Add(copy);
		LinkLabel updates = Guide("检查更新", ReleasesUrl);
		updates.AccessibleDescription = "在默认浏览器中打开 GitHub 发布页";
		updates.Margin = new Padding(5, 7, 7, 3);
		flowLayoutPanel.Controls.Add(updates);
		base.Controls.Add(flowLayoutPanel);
		AddTopic("怎么用",
			"第一次用，先点“一键配置”",
			"只想看跑道，点“只看路线”就行。想让 Windows 收到模拟位置，先点“一键配置”。看到“配置完成”，再开始下面的步骤。",
			"开始前选跑区",
			"点主窗口右上方的跑区名称，选择海南滨海体育场、沙河运动场、西土城运动场或海南游泳馆旁田径场。在微信小程序里也要自行选择相同的跑区。要换跑区，请先点“停止预览”或“停止并恢复定位”，等操作完成。",
			"怎么看跑道",
			"四个跑区都用暗色矢量示意图，上北下南，配有 25 米比例尺。蓝线是跑步路线，粉色圆点是当前模拟位置。打卡点、打卡状态和实际里程以微信小程序为准。",
			"1　在模拟器点“开始模拟”",
			"程序会自动等待微信进入跑步页。看到“最近回读”后，打开电脑版微信里的「BUPT智慧体育」，核对地图上的位置和跑区。",
			"2　在微信小程序里点“开始乐跑”",
			"只保留一个跑步窗口，不要最小化。模拟器识别到跑步页上的“长按暂停”后，会尝试自动绑定左上角的小房子图标并定时刷新。若提示手动绑定，把鼠标停在小房子上，看到“已刷新”再移开。",
			"3　用完点“停止并恢复定位”",
			"再点一次模拟器的主按钮，就会停止刷新和模拟并恢复 Windows 定位。若出现“重试恢复”，请点它并等待确认。跑步记录需要你在微信小程序里结束和提交。",
			"可选　按微信里程自动暂停",
			"开始模拟后点“自动暂停（关）”开启，再点可取消。每轮随机选定 5.01 到 5.89 公里间的识别起点，切换开关不会重抽。估算里程达到起点后，才开始核对微信里程和打卡状态。小程序可放在后台或副屏，请只保留一个跑步窗口，不要最小化。微信需提供跑步页读数和暂停按钮位置。自动暂停只在主窗口显示提示，不抢焦点或移动鼠标。",
			"读数和打卡",
			"同一窗口连续两次读到的里程都超过 5 公里且未满 6 公里，变化合理并确认本轮识别到的所有点均已打卡，才会暂停。打卡点名单不全时请核对小程序。遇到未打卡的粉红色提示，请在小程序中手动长按暂停，再继续跑步。程序不会替你补卡或继续。读不到时会重试，不按估算值暂停。里程变化异常、已达 6 公里或切换窗口时会关闭自动暂停，请自行核对。",
			"暂停后怎么做",
			"模拟计时、轨迹和刷新暂停后，程序会尝试在同一微信跑步页长按一次“暂停”并核对。若未确认，请手动检查。暂停期间仍保留模拟位置，可以直接点“停止并恢复定位”。",
			"想继续跑步",
			"点原自动暂停开关位置上的“继续模拟”，再自行在微信里点“继续跑步”。模拟器会等微信恢复跑步后自动刷新，本轮不会再次自动暂停。程序不会代你在微信里继续、结束或提交。");
		initialSetup = AddTopic("首次配置",
			"已经开过设备门户",
			"点“一键配置”。等程序核对完本机地址和证书，输入 Windows 设备门户里的用户名和密码，点“连接并保存”。不用自己导入证书。保存后回到主窗口，点“开始模拟”才会发送位置。",
			"第一次在这台电脑上使用",
			"确认需要的 Windows 操作。程序只用内置的两个离线组件，不会在线拉取。安装后会重新检查状态。没有提示重启就直接继续。若提示重启，请先保存工作，再按提示操作。若 Windows 另有待处理更新，请确认后选择“更新并重启”。",
			"在 Windows 里设置门户账号",
			"点“打开 Windows 设置”，开启“开发人员模式”和“设备门户”，保持“身份验证”开启，设置并保存一组门户用户名和密码。切回程序会自动重新检测。若服务刚启动，请等检测结束，或点“重新检测”。",
			"端口为什么不一样",
			"Windows 可能显示 HTTP 入口，程序登录用的是 HTTPS 地址。两者可以不同。程序读取这台电脑登记的端口，不需要猜数字。要指定地址，请展开“高级设置”，勾选“手动填写本机地址”，填写后点“重新检测”。取消勾选即可恢复自动检测。",
			"密码和预览",
			"这里使用门户账号，不是开机 PIN。默认只在本次运行中使用密码。勾选“在这台电脑上记住密码”后由当前 Windows 账户保护。可点“忘记已存密码”清除。打开“高级设置”点“只看路线”，可暂时不用设备门户。");
		var references = Flow();
		references.Dock = DockStyle.Bottom;
		references.Padding = new Padding(0, 4, 0, 0);
		references.Controls.Add(Guide("微软开发人员设置指南", DeveloperGuide));
		references.Controls.Add(Guide("微软设备门户指南", PortalGuide));
		initialSetup.Controls.Add(references);
		AddTopic("连不上怎么办",
			"内置组件不匹配",
			"内置组件适用于匹配的 Windows x64 系统（组件基线 26100）。如果门户已经开启，直接登录即可。系统不匹配时不会强行安装，请在 Windows 完成相应配置后点“重新检测”。",
			"提示证书或地址变了",
			"确认系统时间、门户开关和本机 HTTPS 地址，再点“重新检测”。如果证书或目标已经变化，请重新输入密码。旧版指定过的证书文件不再使用。",
			"门户尚未响应",
			"先看窗口里的 HTTPS 地址。手动地址不会被覆盖。想跟随 Windows 端口变化，请取消“手动填写本机地址”，点“重新检测”。服务启动后仍有问题，可点“查看详情”。",
			"用户名或密码不对",
			"在 Windows 设备门户设置里确认已启用身份验证、账号已保存。重新输入后点“连接并保存”。要换账号，可先在高级设置中忘记原密码。",
			"一直在等 Windows 定位读数",
			"先看“最近回读”的时间是否在更新。若在更新，打开“Windows 设置 → 隐私和安全性 → 位置”，检查 Windows 和桌面应用的位置权限。Windows 读到轨迹和小程序页面刷新是两件事。",
			"已经有别的定位会话，或停止后没恢复",
			"先在原程序里停止。仍未恢复时，请用浏览器打开模拟器里显示的本机 HTTPS 地址，在 Location 页面核对 Override。确认没有其他程序使用后再手动关闭。");
		AddTopic("小程序刷新",
			"为什么还在等待跑步页？",
			"点“开始模拟”后，还要在微信小程序里自行点“开始乐跑”。只保留一个跑步窗口，确认用时正在增加。小程序暂停或最小化时，刷新也会暂停。回到同一跑步页继续跑步后，刷新会自动恢复。",
			"提示手动绑定小房子怎么办？",
			"把微信跑步窗口切到前台。按提示把鼠标停在小程序左上角的小房子图标上约 5 秒，看到“已刷新”再移开，无需点击。",
			"次数在增加，里程却没动",
			"次数只表示刷新了几次。通常每 3 到 5 秒刷新一次。请检查小程序仍在计时、窗口没有最小化，模拟器里的回读时间也在更新。",
			"两边的里程和配速为什么不同？",
			"主窗口从开始模拟时计时，按轨迹估算里程和配速。小程序从开始乐跑时计时，有自己的计算方式。查看跑步记录时以小程序的显示为准。",
			"怎么停止刷新？",
			"点“停止并恢复定位”会同时停止刷新和模拟，恢复 Windows 定位。暂停时也可以点这个按钮。预览时点“停止预览”即可。");
		AddTopic("升级和卸载",
			"收到更新提示",
			"确认后会在浏览器中下载新版。也可以点下方“检查更新”查看正式发布页。先保存工作、停止模拟，确认定位已恢复，再退出旧版。",
			"安装下载的版本",
			"用向导安装的 v1.0.0 至 v1.0.4 均可直接升级到 v1.0.5。打开安装包，核对原目录、安装范围和版本，点“确认升级”。升级会保留快捷方式和个人设置。点“取消”可以继续使用原版本。",
			"要换目录或卸载",
			"在 Windows 的“已安装的应用”中卸载，再选择新的空文件夹安装。卸载保留个人设置和 Windows 设备门户。如需移除保存的凭据，请先点“忘记已存密码”。");
		topics.SelectedIndexChanged += delegate
		{
			UpdateActions();
		};
		base.Shown += delegate
		{
			UpdateActions();
		};
		UpdateActions();
		ResumeLayout(performLayout: true);
	}

	internal void ShowInitialSetup()
	{
		topics.SelectedTab = initialSetup;
		RichTextBox richTextBox = TopicText();
		richTextBox.Select(0, 0);
		richTextBox.ScrollToCaret();
		if (base.Visible)
		{
			richTextBox.Focus();
		}
	}

	private void UpdateActions()
	{
		bool flag = topics.SelectedTab == initialSetup;
		tutorial.Visible = !flag;
		portalSettings.Visible = this.OpenPortalSettingsRequested != null;
		copy.Text = "复制本页";
	}

	private RichTextBox TopicText()
	{
		return (RichTextBox)topics.SelectedTab.Tag;
	}

	private void CopyTopic()
	{
		string newLine = Environment.NewLine;
		string text = topics.SelectedTab.Text + newLine + newLine + TopicText().Text.TrimEnd();
		if (topics.SelectedTab == initialSetup)
		{
			string text2 = text;
			text = text2 + newLine + newLine + "微软开发人员设置指南" + newLine + "https://learn.microsoft.com/zh-cn/windows/advanced-settings/developer-mode" + newLine + "微软桌面设备门户指南" + newLine + "https://learn.microsoft.com/zh-cn/windows/advanced-settings/device-portal-desktop";
		}
		try
		{
			Clipboard.SetText(text);
			copy.Text = "已复制本页";
		}
		catch (ExternalException)
		{
			MessageBox.Show(this, "剪贴板正在使用，请稍后再试。", "复制本页", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}
	}

	private static FlowLayoutPanel Flow()
	{
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel();
		flowLayoutPanel.AutoSize = true;
		flowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		flowLayoutPanel.WrapContents = true;
		flowLayoutPanel.Margin = Padding.Empty;
		flowLayoutPanel.FlowDirection = FlowDirection.LeftToRight;
		return flowLayoutPanel;
	}

	private static Button Command(string caption, Action action, bool primary = false)
	{
		var button = new Button { Text = caption, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Padding = new Padding(6, 3, 6, 3), Margin = new Padding(0, 0, 7, 3), Cursor = Cursors.Hand };
		AppTheme.StyleButton(button, primary);
		button.Click += delegate { action(); };
		return button;
	}

	private LinkLabel Guide(string caption, string uri)
	{
		var link = new LinkLabel { Text = caption, AutoSize = true, Margin = new Padding(0, 3, 14, 4),
			LinkColor = AppTheme.Route, ActiveLinkColor = AppTheme.Accent, VisitedLinkColor = AppTheme.Route };
		link.LinkClicked += delegate
		{
			try
			{
				using (Process.Start(new ProcessStartInfo(uri)
				{
					UseShellExecute = true
				}))
				{
				}
			}
			catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is System.Security.SecurityException || ex is NotSupportedException)
			{
				MessageBox.Show(this, "无法打开默认浏览器。请手动访问以下网址。\r\n\r\n" + uri + "\r\n\r\n" + ex.Message,
					caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
		};
		return link;
	}

	private TabPage AddTopic(string title, params string[] sections)
	{
		var tabPage = new TabPage(title) { UseVisualStyleBackColor = false, BackColor = AppTheme.Panel,
			ForeColor = AppTheme.Text, Padding = new Padding(13, 10, 8, 8) };
		RichTextBox text = new RichTextBox
		{
			ReadOnly = true,
			BorderStyle = BorderStyle.None,
			BackColor = AppTheme.Panel,
			ForeColor = AppTheme.Text,
			Dock = DockStyle.Fill,
			DetectUrls = false,
			WordWrap = true,
			ScrollBars = RichTextBoxScrollBars.Vertical,
			AccessibleName = title + "说明",
			HideSelection = false,
			ShortcutsEnabled = true
		};
		AppTheme.ThemeScrollbars(text);
		tabPage.Tag = text;
		tabPage.Controls.Add(text);
		topics.TabPages.Add(tabPage);
		using (var selectionFont = new Font(Font.FontFamily, 11.5f, FontStyle.Bold))
		using (var bodyFont = new Font(Font.FontFamily, 10.5f, FontStyle.Bold))
		{
			for (int i = 0; i < sections.Length; i += 2)
			{
				text.SelectionFont = selectionFont;
				text.SelectionColor = AppTheme.Accent;
				text.AppendText(sections[i] + Environment.NewLine);
				text.SelectionFont = bodyFont;
				text.SelectionColor = text.ForeColor;
				text.AppendText(sections[i + 1] + Environment.NewLine + Environment.NewLine);
			}
		}
		text.KeyDown += delegate(object sender, KeyEventArgs e)
		{
			if (e.Control && e.KeyCode == Keys.A)
			{
				text.SelectAll();
				e.SuppressKeyPress = true;
			}
		};
		text.Select(0, 0);
		text.ScrollToCaret();
		return tabPage;
	}

	protected override void OnLoad(EventArgs e)
	{
		base.OnLoad(e);
		Size size = Screen.FromControl(base.Owner ?? this).WorkingArea.Size;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, size.Width), Math.Min(MinimumSize.Height, size.Height));
		base.Size = new Size(Math.Min(base.Width, size.Width), Math.Min(base.Height, size.Height));
	}
}
