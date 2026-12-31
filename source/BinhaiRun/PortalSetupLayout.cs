using System;
using System.Drawing;
using System.Windows.Forms;

namespace BinhaiRun;

internal sealed partial class PortalSetupDialog
{
	private readonly Label[] steps = new Label[3];
	private readonly Label heading = Caption(16, true);
	private readonly Label detail = Caption(10.5f, true);
	private readonly Label endpoint = Caption(10.5f, true);
	private readonly Label note = Caption(10.5f, true);
	private readonly Label addressHint = Caption(10.5f, true);
	private readonly Label routeHint = Caption(10.5f, true);
	private readonly TextBox address = Field("门户地址");
	private readonly CheckBox manual = Option("手动填写本机地址", new Padding(0, 6, 8, 5));
	private readonly TextBox user = Field("门户用户名");
	private readonly TextBox password = Field("门户密码");
	private readonly CheckBox remember = Option("在这台电脑上记住密码", new Padding(2, 7, 5, 3));
	private readonly TextBox diagnostic = new TextBox { Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
		BorderStyle = BorderStyle.None, BackColor = AppTheme.Panel, ForeColor = AppTheme.Text,
		AccessibleName = "详细检测结果", Dock = DockStyle.Top, Height = 122, Visible = false };
	private readonly Button next = ButtonFor("重新检测", true);
	private readonly Button again = ButtonFor("重新检测");
	private readonly Button close = ButtonFor("返回");
	private readonly Button toggle = ButtonFor("高级设置");
	private readonly Button more = ButtonFor("查看详情");
	private readonly Button copy = ButtonFor("复制结果");
	private readonly Button forget = ButtonFor("忘记已存密码");
	private readonly Button settings = ButtonFor("打开 Windows 设置");
	private readonly Button home = ButtonFor("打开门户首页");
	private readonly Button location = ButtonFor("位置权限");
	private readonly Button help = ButtonFor("查看配置说明");
	private readonly Button route = ButtonFor("只看路线");
	private readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
	private readonly TableLayoutPanel body = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true,
		AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
	private readonly TableLayoutPanel account = Fields();
	private readonly TableLayoutPanel addressLine = Fields();
	private readonly FlowLayoutPanel tools = Flow();
	private bool expanded;
	private bool showDetails;

	private static TextBox Field(string name) => new TextBox { Dock = DockStyle.Fill, AccessibleName = name, MaxLength = 300,
		BorderStyle = BorderStyle.FixedSingle, BackColor = AppTheme.Surface, ForeColor = AppTheme.Text };

	private static CheckBox Option(string text, Padding margin)
	{
		var option = new CheckBox { AutoSize = true, Text = text, Margin = margin, FlatStyle = FlatStyle.Flat,
			UseVisualStyleBackColor = false, BackColor = AppTheme.Canvas, ForeColor = AppTheme.Text };
		option.CheckedChanged += delegate { option.ForeColor = option.Checked ? AppTheme.Accent : AppTheme.Text; };
		return option;
	}

	private static TableLayoutPanel Fields()
	{
		var panel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true,
			AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 4, 0, 2) };
		panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		return panel;
	}

	private static FlowLayoutPanel Flow(params Control[] controls)
	{
		var line = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
			WrapContents = true, Margin = Padding.Empty };
		line.Controls.AddRange(controls);
		return line;
	}

	private static Label Caption(float size, bool bold = false) => new Label
	{
		AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, UseMnemonic = false,
		Margin = new Padding(0, 4, 0, 4), Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
		ForeColor = bold ? AppTheme.Text : AppTheme.Muted, TextAlign = ContentAlignment.MiddleLeft
	};

	private static Button ButtonFor(string text, bool primary = false)
	{
		var b = new PillButton { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
			Text = text, Cursor = Cursors.Hand, Padding = new Padding(7, 3, 7, 3), Margin = new Padding(0, 3, 6, 3) };
		AppTheme.StyleButton(b, primary);
		return b;
	}

	private void BuildLayout(bool advanced)
	{
		expanded = advanced;
		Text = "设备门户配置 · 北邮校园跑模拟器";
		Font = new Font("Microsoft YaHei UI", 10f);
		AppTheme.ApplyWindow(this);
		AppTheme.ThemeScrollbars(scroll);
		AppTheme.ThemeScrollbars(diagnostic);
		AutoScaleDimensions = new SizeF(96f, 96f);
		AutoScaleMode = AutoScaleMode.Dpi;
		StartPosition = FormStartPosition.CenterParent;
		MinimizeBox = false;
		ShowInTaskbar = false;
		ClientSize = new Size(650, advanced ? 612 : 430);
		MinimumSize = new Size(420, 355);
		Padding = new Padding(18, 15, 18, 12);

		var strip = new TableLayoutPanel { Dock = DockStyle.Top, Height = 45, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
		string[] captions = { "1   检查组件", "2   开启门户", "3   验证并连接" };
		for (int i = 0; i < steps.Length; i++)
		{
			strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
			steps[i] = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = captions[i],
				Font = new Font(Font, FontStyle.Bold), Margin = new Padding(i == 0 ? 0 : 3, 0, 0, 6) };
			strip.Controls.Add(steps[i], i, 0);
		}
		var footer = Flow(next, close, again, toggle);
		footer.Dock = DockStyle.Bottom;
		footer.FlowDirection = FlowDirection.RightToLeft;
		footer.Padding = new Padding(0, 7, 0, 0);
		Controls.Add(scroll);
		Controls.Add(footer);
		Controls.Add(strip);
		scroll.Controls.Add(body);
		body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		heading.Margin = new Padding(0, 10, 0, 5);
		detail.ForeColor = AppTheme.Text;
		endpoint.ForeColor = AppTheme.Accent;
		address.ReadOnlyChanged += delegate
		{
			address.BackColor = address.ReadOnly ? AppTheme.Panel : AppTheme.Surface;
			address.ForeColor = address.ReadOnly ? AppTheme.Muted : AppTheme.Text;
		};
		addressLine.Controls.Add(manual, 0, 0);
		addressLine.Controls.Add(address, 1, 0);
		addressHint.Text = "可填 Windows 显示的本机 HTTP 入口或本机 HTTPS 地址。登录只使用 HTTPS。";
		password.UseSystemPasswordChar = true;
		for (int i = 0; i < 2; i++)
		{
			TextBox field = i == 0 ? user : password;
			var label = Caption(10.5f, true);
			label.Text = field.AccessibleName;
			label.Margin = new Padding(0, 5, 10, 5);
			label.Anchor = AnchorStyles.Left;
			account.Controls.Add(label, 0, i);
			account.Controls.Add(field, 1, i);
		}
		account.Controls.Add(Flow(remember, forget), 1, 2);
		tools.Controls.AddRange(new Control[] { settings, home, location, help, route });
		routeHint.Text = "“只看路线”保留已保存的账号设置，预览时不会更改 Windows 定位。";
		foreach (Control control in new Control[] { heading, detail, endpoint, addressLine, addressHint, account, note,
			tools, routeHint, Flow(more, copy), diagnostic })
		{
			body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			body.RowCount = body.RowStyles.Count;
			body.Controls.Add(control, 0, body.RowCount - 1);
		}
		scroll.ClientSizeChanged += delegate { LimitText(); };
		CancelButton = close;
	}

	protected override void OnLoad(EventArgs e)
	{
		base.OnLoad(e);
		Rectangle area = Screen.FromControl(Owner ?? this).WorkingArea;
		MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
		Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
		FitTo(area);
	}

	private void FitTo(Rectangle area)
	{
		Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)),
			Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
		LimitText();
	}

	private void LimitText()
	{
		int width = Math.Max(100, scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 5);
		foreach (Label label in new[] { heading, detail, endpoint, note, addressHint, routeHint })
			label.MaximumSize = new Size(width, 0);
	}

	private void ToggleAdvanced()
	{
		expanded = !expanded;
		allowAutomatic = false;
		if (expanded && WindowState == FormWindowState.Normal)
		{
			Rectangle area = Screen.FromControl(this).WorkingArea;
			Height = Math.Min(area.Height, Math.Max(Height, 650 * DeviceDpi / 96));
			FitTo(area);
		}
		UpdateControls();
		if (expanded) scroll.ScrollControlIntoView(addressLine);
		else scroll.AutoScrollPosition = Point.Empty;
	}

	private void UpdateControls()
	{
		if (dead) return;
		bool idle = activity == Activity.Idle && !restartRequested;
		bool editable = idle || activity == Activity.Checking;
		body.SuspendLayout();
		toggle.Text = expanded ? "收起高级设置" : "高级设置";
		toggle.Enabled = editable;
		account.Visible = expanded || stage == Next.Connect;
		account.Enabled = addressLine.Enabled = editable;
		tools.Visible = routeHint.Visible = addressLine.Visible = addressHint.Visible = expanded;
		forget.Visible = options.Password.Length > 0 || options.SavedSecretUnreadable;
		forget.Enabled = idle;
		settings.Visible = stage != Next.Settings;
		tools.Enabled = editable;
		settings.Enabled = idle;
		next.Enabled = idle;
		again.Visible = stage != Next.Inspect;
		again.Enabled = idle;
		close.Enabled = activity != Activity.Installing;
		close.Text = stage == Next.Restart ? "稍后重启" : "返回";
		AcceptButton = idle && stage == Next.Connect ? next : null;
		more.Visible = diagnostic.TextLength > 0;
		more.Text = showDetails ? "收起详情" : "查看详情";
		copy.Visible = diagnostic.Visible = showDetails && diagnostic.TextLength > 0;
		body.ResumeLayout(true);
	}

	private void Page(int index, string title, string message, Next action, string primary, string hint = "", bool problem = false)
	{
		if (dead) return;
		stage = action;
		heading.Text = title;
		heading.ForeColor = problem ? AppTheme.Warning : AppTheme.Text;
		detail.Text = message;
		note.Text = hint;
		note.Visible = hint.Length > 0;
		for (int i = 0; i < steps.Length; i++)
		{
			steps[i].ForeColor = i == index ? AppTheme.OnAccent : (i < index ? AppTheme.Accent : AppTheme.Muted);
			steps[i].BackColor = i == index ? AppTheme.Accent : (i < index ? AppTheme.Surface : AppTheme.Panel);
		}
		next.Text = primary;
		UpdateControls();
		scroll.AutoScrollPosition = Point.Empty;
	}
}
