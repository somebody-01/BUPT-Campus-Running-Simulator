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

	private const string ReleasesUrl = "https://github.com/somebody-01/BUPT-Campus-Network-Simulator/releases";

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
		base.ClientSize = new Size(700, 505);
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
		tutorial = Command("初次配置教程", ShowInitialSetup);
		portalSettings = Command("打开设备门户设置", delegate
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
		AddTopic("快速开始", "首次连接", "打开模拟器的「设备门户设置」，核对本机地址，按需填写门户用户名和密码。点「测试连接」，成功后勾选「开始模拟时，将位置发送到 Windows 设备门户」，点「应用设置」。", "下次打开程序", "上次应用的地址、用户名、证书选择和发送开关会自动载入。门户需要密码时，先打开「设备门户设置」重新填入本次密码，点「测试连接」。显示「连接成功」后点「应用设置」。", "1. 先开始模拟", "在模拟器点「开始模拟」，等设备门户显示「最近回读」。打开微信小程序，确认地图上的定位点已经到了滨海体育场操场附近。", "2. 在小程序开始跑步", "在微信小程序点「开始乐跑」，进入跑步页面。等「用时」开始计时，确认左上角能看到小房子。", "3. 回模拟器开始采样", "点「开始采样」。按钮下方会显示已刷新的次数，小程序会陆续更新里程。", "4. 达到里程后停止模拟", "每圈 400 米，跑完一圈会接着跑下一圈。等小程序显示的里程达到你的目标，在模拟器点「停止模拟」，位置输出和小房子采样会一起停止。要结束本次跑步记录，再按小程序页面的提示操作。");
		initialSetup = AddTopic("初次配置教程", "1. 在 Windows 打开开发人员模式", "在 Windows 11 25H2 及以后版本，按 Win + I，进入「系统 → 高级」，在开发人员选项中打开「开发人员模式」，按提示确认。较早版本可在 Windows 设置里搜索「开发者设置」或「开发人员模式」。这一步需要管理员权限。", "2. 尝试打开设备门户", "在同一处打开「设备门户」（Device Portal）。开关能打开且显示访问地址时，展开选项，启用身份验证，设置并保存门户用户名和密码，然后转到第 4 步。若 Windows 提示缺少开发人员模式包，或安装提示未能完成，按第 3 步补齐组件。", "3. 缺少组件时，从内置包或镜像安装", "回到模拟器，在「设备门户设置」点「从镜像拉取并配置…」。选择适配本机的内置离线组件、Windows 在线镜像，或匹配本机系统的本地或共享 FoD（按需功能）目录、ISO 镜像。「仅获取组件」只准备安装文件。要安装并配置，点「获取并自动配置」，按 Windows 提示确认，等待操作结果。", "刚装入新组件后，手动重启电脑", "从上述来源新装了组件时，先保存手头工作，再从 Windows「开始 → 电源」选择「重启」。重启后回到第 1 步的 Windows 设置页面，重新打开「设备门户」，启用身份验证并设置门户用户名和密码。再打开模拟器，在「设备门户设置 → 从镜像拉取并配置…」点「重新检测」。若初次检测就显示组件已安装、门户已就绪，直接返回「设备门户设置」测试连接即可。", "4. 填入本机 HTTPS 地址和门户账号", "返回模拟器的「设备门户设置」。检测获得的本机地址会回填，也可点「检测本机地址」。手动填写时，将 localhost 与这台电脑实际的 HTTPS 端口组合。例如端口为 50443 时，填 https://localhost:50443。将 Windows 设备门户里设置的用户名和密码填入对应栏。", "5. 核对 HTTPS 证书", "首次使用可点「使用自动核对」，查看当前地址返回的证书和核对结果。已有门户公有证书或签发根证书时，可点「选择证书文件」，选取 CER、CRT、DER 或 PEM 文件。需要保存一份已核对的门户证书，可点「导出门户证书…」。", "6. 测试连接并应用", "点「测试连接」。看到「连接成功」后，勾选「开始模拟时，将位置发送到 Windows 设备门户」，再点「应用设置」。若提示身份验证失败，重新核对门户账号和密码。若提示连接失败，核对系统开关、HTTPS 端口和证书。", "下次打开程序", "模拟器会记住地址、用户名、证书选择和发送开关。密码仅在当前程序运行期间使用。下次启动后，若门户要求身份验证，在「设备门户设置」重新填写密码并应用。");
		FlowLayoutPanel flowLayoutPanel2 = Flow();
		flowLayoutPanel2.Dock = DockStyle.Bottom;
		flowLayoutPanel2.Padding = new Padding(0, 4, 0, 0);
		flowLayoutPanel2.Controls.Add(Guide("微软开发人员设置指南", "https://learn.microsoft.com/zh-cn/windows/advanced-settings/developer-mode"));
		flowLayoutPanel2.Controls.Add(Guide("微软桌面设备门户指南", "https://learn.microsoft.com/zh-cn/windows/advanced-settings/device-portal-desktop"));
		initialSetup.Controls.Add(flowLayoutPanel2);
		AddTopic("开始采样相关问题说明", "什么时候点「开始采样」？", "先在模拟器点「开始模拟」。等设备门户显示「最近回读」，在电脑版微信打开「BUPT智慧体育」。确认地图已定位到操场，点「开始乐跑」。等跑步页的「用时」开始走，再回模拟器点「开始采样」。", "找不到左上角的小房子怎么办？", "把小程序还原到跑步页。出现 5 秒倒计时选图标时，把鼠标停在小房子图案上，直到提示已绑定。绑定后可以移开鼠标。若采样因窗口关闭、最小化或页面切换而停止，还原跑步页后重新点「开始采样」。", "多久刷新一次，为什么中间会有间隔？", "模拟器每秒生成一个定位点。小房子通常每 3、4 或 5 秒刷新一次，平均约 4 秒。启用设备门户时，程序等本次坐标回读成功才刷新。定位延迟会跳过错过的点，恢复后从新点继续。", "点击次数在涨，小程序公里数却没变？", "次数表示程序已向小房子发送刷新。检查小程序是否仍在跑步页、用时是否在走，并查看设备门户的最近回读时间是否更新。小程序的里程会分段增加，相邻两次刷新可能显示同一公里数。", "设备门户显示「未启用」，位置发到哪里了？", "此时模拟器在本机 TCP 127.0.0.1:29471 输出 NMEA 定位数据。要把位置发送到 Windows，先停止模拟，进入「设备门户设置」勾选发送开关并应用，再开始模拟。", "「Windows 定位连接」为 0 怎么看？", "显示 1 表示本机 Windows 定位连续读到与模拟轨迹匹配的移动坐标。刚开始或有效读数过期时会显示 0。先看设备门户回读时间。若回读持续更新但定位仍为 0，可通过「设备门户设置 → 位置权限」检查桌面应用的位置权限。", "为什么小程序的配速、用时和主窗不一样？", "主窗从「开始模拟」计时，按坐标移动量的约 1.83 倍估算里程并换算配速。小程序从「开始乐跑」计时，按它已记录的公里数显示平均配速。起跑初期或刚更新里程时，读数容易跳动。判断是否达到目标里程时，看小程序自己的公里数。", "「停止采样」和「停止模拟」分别停什么？", "「停止采样」只停点击，模拟器继续输出位置，之后可再点「开始采样」。「停止模拟」会同时停采样并结束本轮定位输出。小程序的计时和本次记录由它自己的跑步页控制，请按页面提示结束。");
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
		portalSettings.Visible = flag && this.OpenPortalSettingsRequested != null;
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
