using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace BinhaiRun;

internal sealed class HelpDialog : Form
{
	private const string DeveloperGuide = "https://learn.microsoft.com/zh-cn/windows/advanced-settings/developer-mode";

	private const string PortalGuide = "https://learn.microsoft.com/zh-cn/windows/advanced-settings/device-portal-desktop";

	private const string ReleasesUrl = "https://github.com/somebody-01/BUPT-Campus-Running-Simulator/releases";

	// The native tab widths may be calculated at 96 DPI while the owner-drawn
	// labels use the scaled font. Measure with the same flags used for painting.
	private sealed class TopicTabs : TabControl
	{
		private const TextFormatFlags LabelFlags = TextFormatFlags.HorizontalCenter |
			TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
			TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

		private bool sizing;
		private int gutter;

		internal TopicTabs()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
				ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			Multiline = true;
			Appearance = TabAppearance.Buttons;
			SizeMode = TabSizeMode.Fixed;
			SelectedIndexChanged += delegate { Invalidate(); };
			GotFocus += delegate { Invalidate(); };
			LostFocus += delegate { Invalidate(); };
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			FitTabs();
		}

		protected override void OnSizeChanged(EventArgs e)
		{
			base.OnSizeChanged(e);
			FitTabs();
		}

		protected override void OnFontChanged(EventArgs e)
		{
			base.OnFontChanged(e);
			FitTabs();
		}

		protected override void OnDpiChangedAfterParent(EventArgs e)
		{
			base.OnDpiChangedAfterParent(e);
			FitTabs();
		}

		private void FitTabs()
		{
			if (sizing || !IsHandleCreated || TabCount == 0 || ClientSize.Width <= 0) return;
			sizing = true;
			try
			{
				using var g = CreateGraphics();
				int width = 0, height = Font.Height;
				foreach (TabPage page in TabPages)
				{
					Size measure = TextRenderer.MeasureText(g, page.Text, Font, Size.Empty, LabelFlags);
					width = Math.Max(width, measure.Width);
					height = Math.Max(height, measure.Height);
				}
				gutter = Math.Max(2, height / 7);
				int minWidth = width + height + 2 * gutter;
				int space = ClientSize.Width - 2 * gutter;
				// Reserve the native gap between tab buttons.
				var item = new Size(Math.Max(minWidth, space / TabCount - 4), height * 2);
				if (ItemSize != item) ItemSize = item;
			}
			finally { sizing = false; }
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			using var background = new SolidBrush(AppTheme.Canvas);
			e.Graphics.FillRectangle(background, ClientRectangle);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			var g = e.Graphics;
			using var panel = new SolidBrush(AppTheme.Panel);
			g.FillRectangle(panel, 0, DisplayRectangle.Top - 1, ClientSize.Width, ClientSize.Height);
			for (int i = 0; i < TabCount; i++)
			{
				bool selected = i == SelectedIndex;
				Rectangle bounds = GetTabRect(i);
				bounds.Inflate(-gutter, -gutter);
				if (bounds.Width < 1 || bounds.Height < 1) continue;
				AppTheme.PaintSurface(g, bounds, bounds.Height / 2f, selected ? AppTheme.Primary : AppTheme.Surface);
				TextRenderer.DrawText(g, TabPages[i].Text, Font, bounds, AppTheme.Text, LabelFlags);
				if (selected && Focused && ShowFocusCues)
					ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(bounds, -gutter, -gutter), AppTheme.Text, AppTheme.Primary);
			}
			base.OnPaint(e);
		}
	}

	private readonly TabControl topics;

	private readonly TabPage initialSetup;

	private readonly Button tutorial;

	public HelpDialog()
	{
		SuspendLayout();
		Text = "使用说明 · 北邮校园跑模拟器";
		Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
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
			AccessibleName = "说明主题"
		};
		base.Controls.Add(topics);
		FlowLayoutPanel flowLayoutPanel = Flow();
		flowLayoutPanel.Padding = new Padding(0, 6, 0, 0);
		flowLayoutPanel.Dock = DockStyle.Bottom;
		tutorial = Command("查看配置步骤", ShowInitialSetup);
		flowLayoutPanel.Controls.Add(tutorial);
		LinkLabel updates = Guide("检查更新", ReleasesUrl);
		updates.AccessibleDescription = "在默认浏览器中打开 GitHub 发布页";
		updates.Margin = new Padding(7, 7, 7, 3);
		flowLayoutPanel.Controls.Add(updates);
		base.Controls.Add(flowLayoutPanel);

		AddTopic("怎么用",
			"打字时请留意微信刷新",
			"小程序通常每 3–5 秒刷新一次，**可能打断打字、输入法选字或鼠标拖动**。放到后台或副屏也可能发生。需要专心输入时，可在微信里手动暂停，确认刷新停止后再输入。",
			"1　选跑区",
			"在主窗口顶部选跑区。蓝线是路线，粉色圆点是模拟位置。周边建筑和道路仅供辨认方向。只想预览，点“只看路线”，看完点“停止预览”。要配合微信使用，请继续下面的步骤。",
			"2　点“开始模拟”",
			"第一次使用请先按“首次配置”页的步骤登录。等“定位状态”里的“最近回读”开始更新，再打开电脑版微信的「BUPT智慧体育」，**选择相同跑区**并核对地图位置。",
			"3　在微信里点“开始乐跑”",
			"只保留一个跑步窗口，**不要最小化**。出现“长按暂停”后会自动刷新。若提示绑定，把鼠标停在小程序左上角的小房子图标上约 5 秒，看到“小房子已绑定”再移开，无需点击。",
			"4　手动暂停或继续",
			"需要暂停时，在微信里按住“长按暂停”。此时只停止刷新，**模拟器仍会计时并发送位置**。回到同一页面点“继续跑步”，刷新会自动恢复。",
			"5　结束本轮并恢复定位",
			"在微信里暂停后，点“结束跑步”，核对并手动提交记录。再点模拟器的**“停止并恢复定位”**，等提示“已确认本轮定位覆盖结束”后再退出或换跑区。若出现“重试恢复”，请点它。",
			"两边的里程为什么不同",
			"模拟器从开始模拟时计时，按轨迹估算里程。微信从开始乐跑时计时。“已刷新”只表示发送刷新操作的次数，**实际公里数请看微信跑步页**。",
			"反作弊与兼容性",
			"刷新前会核对定位回读、微信窗口和跑步页状态，减少误操作。请遵守学校的跑步和反作弊规定，**成绩是否有效以校方判定为准**。若微信或小程序更新导致功能失效，我会尽快排查并发布兼容更新。");

		initialSetup = AddTopic("首次配置",
			"只看路线可以跳过配置",
			"点主窗口的“只看路线”即可预览，不会更改 Windows 定位或刷新微信。若主按钮显示“开始模拟”或“先登录门户”，先到“高级设置”选“只看路线”，回主窗口再点一次。",
			"1　从主窗口点“一键配置”",
			"程序会检查 Windows 设备门户。看到“证书已核对，请登录”时，**直接跳到第 3 步**。若正在模拟或预览，请先结束本轮。",
			"2　未开启设备门户时",
			"按提示确认安装匹配的离线组件。若 Windows 要求重启，请**先保存工作**。重启后若配置窗口没有打开，再点“一键配置”。",
			"在 Windows 中设置账号",
			"点“打开 Windows 设置”，开启“开发人员模式”和“设备门户”，**保持“身份验证”开启**。设置并保存门户用户名和密码。切回模拟器等待自动检测，或点“重新检测”。",
			"3　登录并保存",
			"输入门户用户名和密码，**开机 PIN 无法用于门户登录**。点“连接并保存”，看到“配置完成”后回主窗口。点“开始模拟”才会发送位置。",
			"密码会保存多久",
			"默认只在本次运行中使用。勾选“在这台电脑上记住密码”后，密码由当前 Windows 账户保护。需要清除时，在高级设置中点“忘记已存密码”。",
			"连不上时",
			"Windows 显示的 HTTP 入口和登录用的 HTTPS 端口可能不同。取消“手动填写本机地址”，再点“重新检测”。若提示证书变化，请先核对本机地址和系统时间，再重新登录。");
		var references = Flow();
		references.Dock = DockStyle.Bottom;
		references.Padding = new Padding(0, 4, 0, 0);
		references.Controls.Add(Guide("微软开发人员设置指南", DeveloperGuide));
		references.Controls.Add(Guide("微软设备门户指南", PortalGuide));
		initialSetup.Controls.Add(references);

		topics.SelectedIndexChanged += delegate { UpdateActions(); };
		UpdateActions();
		ResumeLayout(performLayout: true);
	}

	internal void ShowInitialSetup()
	{
		topics.SelectedTab = initialSetup;
		var text = (RichTextBox)initialSetup.Tag;
		text.Select(0, 0);
		text.ScrollToCaret();
		if (Visible) text.Focus();
	}

	private void UpdateActions() => tutorial.Visible = topics.SelectedTab != initialSetup;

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

	private static Button Command(string caption, Action action)
	{
		var button = new PillButton { Text = caption, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 7, 3), Cursor = Cursors.Hand };
		AppTheme.StyleButton(button);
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
				// Only the marked phrases use the purple background. Keep
				// native text selection and line wrapping for the entire page.
				string[] runs = sections[i + 1].Split(new[] { "**" }, StringSplitOptions.None);
				for (int part = 0; part < runs.Length; part++)
				{
					text.SelectionBackColor = part % 2 == 1 ? AppTheme.Primary : text.BackColor;
					text.AppendText(runs[part]);
				}
				text.SelectionBackColor = text.BackColor;
				text.AppendText(Environment.NewLine + Environment.NewLine);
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
		if (Owner?.Icon != null) Icon = Owner.Icon;
		Size size = Screen.FromControl(base.Owner ?? this).WorkingArea.Size;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, size.Width), Math.Min(MinimumSize.Height, size.Height));
		base.Size = new Size(Math.Min(base.Width, size.Width), Math.Min(base.Height, size.Height));
	}
}
