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
		Font = new Font("Microsoft YaHei UI", 10f);
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		base.ClientSize = new Size(732, 580);
		MinimumSize = new Size(460, 330);
		base.StartPosition = FormStartPosition.CenterParent;
		base.ShowInTaskbar = false;
		base.MinimizeBox = false;
		BackColor = Color.White;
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
		topics = new TabControl
		{
			Dock = DockStyle.Fill,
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
		});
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
			"1　回到主窗口，点“开始模拟”",
			"等下方出现“最近回读”，再打开电脑版微信里的「BUPT智慧体育」。先看看小程序地图是否到了滨海体育场。",
			"2　在小程序里点“开始乐跑”",
			"进入跑步页，等“用时”开始走。先别最小化这个窗口。",
			"3　回到模拟器，点“点击「开始乐跑」后点这里”",
			"程序会找到小程序左上角的小房子并定时刷新。出现倒计时时，把鼠标停在小房子图标上，等提示已绑定再移开。",
			"4　用完点“结束模拟并恢复定位”",
			"只停止刷新时，模拟位置仍会继续。要结束，请点“结束模拟并恢复定位”。若出现“重试恢复”，请点它并等待确认。小程序的计时和结束操作要在小程序里完成。");
		initialSetup = AddTopic("首次配置",
			"已开启设备门户？只需要登录",
			"点主窗口的“一键配置”。程序会读取这台电脑的 HTTPS 地址、核对证书。填写设置设备门户时用的用户名和密码，点“连接并保存”。通常无需找端口、导入证书或勾选发送开关。",
			"还没开启？跟着窗口里的提示做",
			"程序会检查开发者组件。需要时，确认管理员提示即可用内置包离线安装。若提示重启，请先保存工作，再点“现在重启…”。登录后配置窗口会自动打开一次。也可稍后手动重启，再点“一键配置”。",
			"出现“打开 Windows 设置”时",
			"点它，开启“开发人员模式”和“设备门户”，保留“身份验证”。设置并保存一组门户用户名和密码。切回模拟器会重新检测，若仍在等待就点“重新检测”。",
			"这里填的是门户账号",
			"填写刚才在设备门户中设置的账号和密码。Windows 开机 PIN 和微信密码都用不上。连接只检查接口，不会自动开始模拟。",
			"下次还要输入密码吗？",
			"默认只在本次运行中使用。勾选“在这台电脑上记住密码”后，连接成功时由 Windows 当前账户保护。想清除时，打开“高级设置”，点“忘记已存密码”。");
		var references = Flow();
		references.Dock = DockStyle.Bottom;
		references.Padding = new Padding(0, 4, 0, 0);
		references.Controls.Add(Guide("微软开发人员设置指南", DeveloperGuide));
		references.Controls.Add(Guide("微软设备门户指南", PortalGuide));
		initialSetup.Controls.Add(references);
		AddTopic("连不上怎么办",
			"内置组件不匹配",
			"内置包适用于匹配的 Windows x64 客户端（组件基线 26100）。程序不会联网拉取或强装不匹配的组件。若系统已配置好门户，可以直接连接。否则请先在 Windows 中完成对应的组件配置。",
			"提示证书或地址变了",
			"重新点“一键配置”，核对显示的本机地址。已选择过旧证书时，可点“改用自动核对”。仍有问题，请检查系统时间，或在高级设置里选择你核对过的门户公有证书。",
			"用户名或密码不对",
			"在 Windows 设备门户设置里确认已启用身份验证、账号已保存。重新输入后点“连接并保存”。要换账号，可先在高级设置中忘记原密码。",
			"一直在等 Windows 定位读数",
			"先看“最近回读”的时间是否在更新。若在更新，打开“高级设置 → 位置权限”，检查 Windows 和桌面应用的位置权限。Windows 读到轨迹和小程序页面刷新是两件事。",
			"已经有别的定位会话，或停止后没恢复",
			"先在原程序里停止。仍未恢复时，请在“高级设置 → 打开门户首页”的 Location 页面核对 Override。确认没有其他程序使用后再手动关闭。");
		AddTopic("小程序刷新",
			"怎么重新绑定小房子？",
			"把微信小程序切回跑步页并保持窗口可见。若刷新已停，再点“点击「开始乐跑」后点这里”。出现 5 秒倒计时，就把鼠标停在左上角的小房子上。",
			"次数在增加，里程却没动",
			"次数只表示刷新了几次。通常每 3 到 5 秒刷新一次。请检查小程序仍在计时、窗口没有最小化，模拟器里的回读时间也在更新。",
			"两边的里程和配速为什么不同？",
			"主窗口从开始模拟时计时，按轨迹估算里程和配速。小程序从开始乐跑时计时，有自己的计算方式。查看跑步记录时以小程序的显示为准。",
			"两个停止按钮有什么区别？",
			"“只停止刷新（模拟继续）”只暂停对小程序的操作。“结束模拟并恢复定位”会停止刷新和位置输出。预览时点“停止预览”即可。");
		topics.Multiline = true;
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

	private static Button Command(string caption, Action action)
	{
		Button button = new Button();
		button.Text = caption;
		button.AutoSize = true;
		button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		button.UseVisualStyleBackColor = true;
		button.Padding = new Padding(6, 3, 6, 3);
		button.Margin = new Padding(0, 0, 7, 3);
		Button button2 = button;
		button2.Click += delegate
		{
			action();
		};
		return button2;
	}

	private LinkLabel Guide(string caption, string uri)
	{
		LinkLabel linkLabel = new LinkLabel();
		linkLabel.Text = caption;
		linkLabel.AutoSize = true;
		linkLabel.Margin = new Padding(0, 3, 14, 4);
		LinkLabel linkLabel2 = linkLabel;
		linkLabel2.LinkClicked += delegate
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
		return linkLabel2;
	}

	private TabPage AddTopic(string title, params string[] sections)
	{
		TabPage tabPage = new TabPage(title);
		tabPage.BackColor = Color.White;
		tabPage.Padding = new Padding(13, 10, 8, 8);
		TabPage tabPage2 = tabPage;
		RichTextBox text = new RichTextBox
		{
			ReadOnly = true,
			BorderStyle = BorderStyle.None,
			BackColor = Color.White,
			ForeColor = Color.FromArgb(44, 54, 58),
			Dock = DockStyle.Fill,
			DetectUrls = false,
			WordWrap = true,
			ScrollBars = RichTextBoxScrollBars.Vertical,
			AccessibleName = title + "说明",
			HideSelection = false,
			ShortcutsEnabled = true
		};
		tabPage2.Tag = text;
		tabPage2.Controls.Add(text);
		topics.TabPages.Add(tabPage2);
		using (Font selectionFont = new Font(Font, FontStyle.Bold))
		{
			for (int i = 0; i < sections.Length; i += 2)
			{
				text.SelectionFont = selectionFont;
				text.SelectionColor = Color.FromArgb(19, 95, 79);
				text.AppendText(sections[i] + Environment.NewLine);
				text.SelectionFont = Font;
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
		return tabPage2;
	}

	protected override void OnLoad(EventArgs e)
	{
		base.OnLoad(e);
		Size size = Screen.FromControl(base.Owner ?? this).WorkingArea.Size;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, size.Width), Math.Min(MinimumSize.Height, size.Height));
		base.Size = new Size(Math.Min(base.Width, size.Width), Math.Min(base.Height, size.Height));
	}
}
