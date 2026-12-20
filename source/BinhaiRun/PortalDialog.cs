using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TrackSystem;

namespace BinhaiRun;

internal sealed class PortalDialog : Form
{
	private enum Check
	{
		Connection,
		Certificate,
		Export
	}

	private readonly TextBox address;

	private readonly TextBox user;

	private readonly TextBox password;

	private readonly TextBox certificate;

	private readonly TextBox certificateInfo;

	private readonly TextBox result;

	private readonly CheckBox usePortal;

	private readonly Panel body;

	private readonly Button save;

	private readonly PortalOptions options;

	private readonly CancellationTokenSource lifetime = new CancellationTokenSource();

	private bool busy;

	public PortalDialog(PortalOptions current)
	{
		SuspendLayout();
		options = current;
		Text = "高级设置 · 北邮校园跑模拟器";
		Font = new Font("Microsoft YaHei UI", 9.5f);
		base.ClientSize = new Size(745, 733);
		MinimumSize = new Size(475, 390);
		base.StartPosition = FormStartPosition.CenterParent;
		base.MaximizeBox = false;
		base.MinimizeBox = false;
		BackColor = Color.White;
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			Height = 53,
			FlowDirection = FlowDirection.RightToLeft,
			Padding = new Padding(12, 5, 12, 4),
			WrapContents = false
		};
		Action action = delegate
		{
			Close();
		};
		Button button = MakeButton("关闭", action);
		button.DialogResult = DialogResult.Cancel;
		save = MakeButton("应用设置", Save);
		flowLayoutPanel.Controls.Add(button);
		flowLayoutPanel.Controls.Add(save);
		Button copyResult = null;
		copyResult = MakeButton("复制结果", delegate
		{
			Clipboard.SetText(result.Text);
			copyResult.Text = "已复制";
		});
		flowLayoutPanel.Controls.Add(copyResult);
		base.AcceptButton = save;
		base.CancelButton = button;
		body = new Panel
		{
			Dock = DockStyle.Fill,
			AutoScroll = true,
			Padding = new Padding(18, 8, 18, 0)
		};
		Panel panel = new Panel
		{
			Dock = DockStyle.Bottom,
			Height = 137,
			Padding = new Padding(18, 0, 18, 0)
		};
		result = Details("操作结果", 103);
		result.TextChanged += delegate
		{
			copyResult.Text = "复制结果";
		};
		panel.Controls.Add(result);
		panel.Controls.Add(Line("操作结果", 27));
		base.Controls.Add(body);
		base.Controls.Add(panel);
		base.Controls.Add(flowLayoutPanel);
		usePortal = new CheckBox
		{
			Dock = DockStyle.Top,
			Height = 36,
			Text = "开始模拟时，将位置发送到 Windows 设备门户",
			Checked = current.Enabled
		};
		string text = current.Address;
		string text2 = "已载入上次应用的门户地址。";
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				text = PortalOptions.DetectHttpsAddress();
				text2 = ((text.Length > 0) ? "已从 Windows 的 HttpsPort 读取门户地址。" : "Windows 未登记门户 HTTPS 端口。可填入开发者设置里显示的本机地址。");
			}
			catch (Exception ex)
			{
				text2 = "读取 Windows 门户端口失败。" + ex.Message;
			}
		}
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			Dock = DockStyle.Top,
			Height = 107,
			ColumnCount = 2,
			RowCount = 3
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90f));
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		address = Field(tableLayoutPanel, "门户地址", text, 0);
		user = Field(tableLayoutPanel, "门户用户名", current.User, 1);
		password = Field(tableLayoutPanel, "门户密码", current.Password, 2);
		password.UseSystemPasswordChar = true;
		FlowLayoutPanel flowLayoutPanel2 = Flow(MakeButton("查看配置说明", OpenSetupHelp), MakeButton("Windows 开发者设置", delegate
		{
			Open("Windows 开发者设置", "ms-settings:developers");
		}));
		FlowLayoutPanel flowLayoutPanel3 = Flow(MakeButton("打开门户首页", delegate
		{
			Open("门户首页", PortalSession.LocalAddress(address.Text.Trim()).AbsoluteUri);
		}), MakeButton("检测本机地址", Detect), MakeButton("位置权限", delegate
		{
			Open("Windows 位置权限", "ms-settings:privacy-location");
		}));
		certificate = new TextBox
		{
			ReadOnly = true,
			Dock = DockStyle.Top,
			Text = current.CertificatePath,
			AccessibleName = "证书文件路径"
		};
		certificateInfo = Details("证书详情", 100);
		FlowLayoutPanel flowLayoutPanel4 = Flow(MakeButton("选择证书文件", ChooseCertificate), MakeButton("导出门户证书…", async delegate
		{
			await CheckPortal(Check.Export);
		}), MakeButton("打开证书目录", delegate
		{
			Open("证书目录", SuggestedFolder());
		}), MakeButton("使用自动核对", async delegate
		{
			SetCertificate("");
			await CheckPortal(Check.Certificate);
		}));
		FlowLayoutPanel flowLayoutPanel5 = Flow(MakeButton("测试连接", async delegate
		{
			await CheckPortal(Check.Connection);
		}), MakeButton("忘记已存密码", ForgetPassword), MakeButton("微软设置说明", delegate
		{
			Open("微软设置说明", "https://learn.microsoft.com/windows/advanced-settings/device-portal-desktop");
		}));
		Label label = Line("HTTPS 证书", 28);
		label.Font = new Font(Font, FontStyle.Bold);
		Control[] array = new Control[10]
		{
			flowLayoutPanel2,
			usePortal,
			tableLayoutPanel,
			flowLayoutPanel3,
			label,
			certificate,
			flowLayoutPanel4,
			certificateInfo,
			flowLayoutPanel5,
			Line("修改地址、账号、密码或证书并应用后，原密码会清除。要重新记住，请用“一键配置”。", 37)
		};
		for (int num = array.Length - 1; num >= 0; num--)
		{
			body.Controls.Add(array[num]);
		}
		SetCertificate(current.CertificatePath);
		ShowResult(text2 + (string.IsNullOrWhiteSpace(text) ? "" : (Environment.NewLine + text)));
		user.TextChanged += delegate { if (options.RememberPassword) password.Clear(); };
		certificate.TextChanged += delegate { if (options.RememberPassword) password.Clear(); };
		address.TextChanged += delegate
		{
			if (options.RememberPassword) password.Clear();
			if (certificate.Text.Length == 0)
			{
				SetCertificate("");
			}
			ShowResult("地址已更改，点击「测试连接」可核对这个地址和当前证书设置。");
		};
		base.FormClosing += delegate
		{
			lifetime.Cancel();
		};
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

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			lifetime.Cancel();
		}
		base.Dispose(disposing);
	}

	private static Label Line(string text, int height)
	{
		Label label = new Label();
		label.Text = text;
		label.Dock = DockStyle.Top;
		label.Height = height;
		label.TextAlign = ContentAlignment.MiddleLeft;
		label.UseMnemonic = false;
		return label;
	}

	private static TextBox Details(string name, int height)
	{
		TextBox textBox = new TextBox();
		textBox.Dock = DockStyle.Top;
		textBox.Height = height;
		textBox.Multiline = true;
		textBox.ReadOnly = true;
		textBox.BackColor = SystemColors.Window;
		textBox.ScrollBars = ScrollBars.Vertical;
		textBox.AccessibleName = name;
		return textBox;
	}

	private static TextBox Field(TableLayoutPanel fields, string name, string value, int row)
	{
		fields.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
		fields.Controls.Add(Line(name, 28), 0, row);
		TextBox textBox = new TextBox();
		textBox.Text = value;
		textBox.MaxLength = 300;
		textBox.Dock = DockStyle.Fill;
		textBox.AccessibleName = name;
		TextBox control = textBox;
		fields.Controls.Add(control, 1, row);
		return control;
	}

	private Button MakeButton(string text, Action action)
	{
		Button button = new Button();
		button.Text = text;
		button.AutoSize = true;
		button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		button.Padding = new Padding(5, 2, 5, 2);
		button.Margin = new Padding(0, 3, 6, 3);
		button.UseVisualStyleBackColor = true;
		Button button2 = button;
		button2.Click += delegate
		{
			try
			{
				action();
			}
			catch (Exception ex)
			{
				ShowResult(text + "失败。" + ex.Message);
			}
		};
		return button2;
	}

	private static FlowLayoutPanel Flow(params Button[] buttons)
	{
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel();
		flowLayoutPanel.Dock = DockStyle.Top;
		flowLayoutPanel.AutoSize = true;
		flowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		flowLayoutPanel.WrapContents = true;
		FlowLayoutPanel flowLayoutPanel2 = flowLayoutPanel;
		flowLayoutPanel2.Controls.AddRange(buttons);
		return flowLayoutPanel2;
	}

	private void Open(string name, string target)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(target);
		processStartInfo.UseShellExecute = true;
		using (Process.Start(processStartInfo))
		{
		}
		ShowResult("已请求 Windows 打开" + name + "。" + Environment.NewLine + target);
	}

	private void OpenSetupHelp()
	{
		using HelpDialog helpDialog = new HelpDialog();
		helpDialog.ShowInitialSetup();
		helpDialog.ShowDialog(this);
	}

	private bool SameAccount()
	{
		return options.Address == address.Text.Trim() && options.User == user.Text
			&& options.CertificatePath == certificate.Text && options.Password == password.Text;
	}

	private void ForgetPassword()
	{
		options.ForgetPassword();
		password.Clear();
		ShowResult("已清除当前 Windows 账户保存的门户密码，下次连接需要重新输入。");
	}

	private void Detect()
	{
		string text = PortalOptions.DetectHttpsAddress();
		string text2 = "读取位置\u3000HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WebManagement\\Service\\HttpsPort";
		if (text.Length == 0)
		{
			ShowResult("未检测到有效的门户 HTTPS 端口。请在 Windows 开发者设置查看设备门户地址。" + Environment.NewLine + text2);
			return;
		}
		address.Text = text;
		ShowResult("已检测并填入\u3000" + text + Environment.NewLine + text2 + Environment.NewLine + "点击「测试连接」可确认门户是否响应。");
	}

	private string SuggestedFolder()
	{
		string text = (string.IsNullOrWhiteSpace(certificate.Text) ? "" : Path.GetDirectoryName(certificate.Text));
		if (string.IsNullOrEmpty(text) || !Directory.Exists(text))
		{
			return PortalOptions.CertificateFolder();
		}
		return text;
	}

	private void SetCertificate(string path)
	{
		certificate.Text = path;
		if (string.IsNullOrWhiteSpace(path))
		{
			certificateInfo.Text = "自动核对模式。点击「使用自动核对」读取当前地址实际返回的 HTTPS 证书。";
			return;
		}
		try
		{
			PortalCertificatePin portalCertificatePin = PortalTls.LoadPin(path);
			using X509Certificate2 cert = new X509Certificate2(portalCertificatePin.CertificateDer);
			certificateInfo.Text = "指定文件 · " + (portalCertificatePin.IsRootAuthority ? "根证书" : "门户证书") + Environment.NewLine + PortalTls.DescribeCertificate(cert);
		}
		catch (Exception ex)
		{
			certificateInfo.Text = "读取指定证书失败。" + ex.Message + Environment.NewLine + path;
		}
	}

	private void ChooseCertificate()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog();
		openFileDialog.Title = "选择门户或签发根的公有证书";
		openFileDialog.InitialDirectory = SuggestedFolder();
		openFileDialog.Filter = "公有证书 (*.cer;*.crt;*.pem;*.der)|*.cer;*.crt;*.pem;*.der|所有文件 (*.*)|*.*";
		using OpenFileDialog openFileDialog2 = openFileDialog;
		if (openFileDialog2.ShowDialog(this) != DialogResult.OK)
		{
			ShowResult("已取消选择证书文件。");
			return;
		}
		try
		{
			PortalTls.LoadPin(openFileDialog2.FileName);
		}
		catch (Exception ex)
		{
			ShowResult("读取证书失败。" + ex.Message + Environment.NewLine + openFileDialog2.FileName);
			return;
		}
		SetCertificate(openFileDialog2.FileName);
		ShowResult("已读取所选文件。点击「测试连接」可核对服务器证书。" + Environment.NewLine + openFileDialog2.FileName);
	}

	private void ShowResult(string message)
	{
		if (!base.IsDisposed && result != null)
		{
			result.Text = DateTime.Now.ToString("HH:mm:ss") + "\u3000" + message;
			result.Select(0, 0);
			result.ScrollToCaret();
		}
	}

	private void SetBusy(bool value)
	{
		busy = value;
		body.Enabled = !value;
		save.Enabled = !value;
	}

	private async Task CheckPortal(Check check)
	{
		if (busy)
		{
			return;
		}
		string title = check switch
		{
			Check.Certificate => "自动核对证书", 
			Check.Connection => "测试连接", 
			_ => "导出门户证书", 
		};
		string target = "";
		PortalSession session = null;
		SetBusy(value: true);
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
		timeout.CancelAfter(TimeSpan.FromSeconds(12.0));
		try
		{
			Uri uri = PortalSession.LocalAddress(address.Text.Trim());
			target = uri.GetLeftPart(UriPartial.Authority);
			ShowResult(title + "中…\u3000" + target);
			session = new PortalSession(target, (check == Check.Connection) ? user.Text : "", (check == Check.Connection) ? password.Text : "", certificate.Text, check == Check.Connection && SameAccount() ? options.PeerSha256 : "")
			{
				CollectCertificateReport = true
			};
			byte[] der = null;
			string outcome;
			if (check == Check.Connection)
			{
				outcome = "连接成功，定位覆盖" + ((await session.TestConnectionAsync(timeout.Token)) ? "已开启" : "已关闭") + "。  GET /ext/location/override";
			}
			else
			{
				der = await session.ReadServerCertificateAsync(timeout.Token);
				outcome = "已读取并验证门户实际返回的证书。";
			}
			if (!lifetime.IsCancellationRequested)
			{
				string details = session.CertificateReport ?? ((uri.Scheme == Uri.UriSchemeHttp) ? "当前地址使用 HTTP，没有 TLS 证书。" : "本次连接未返回证书详情。");
				if (certificate.Text.Length == 0)
				{
					certificateInfo.Text = target + Environment.NewLine + details;
				}
				if (check == Check.Export)
				{
					outcome = SaveExportedCertificate(der);
				}
				ShowResult(outcome + Environment.NewLine + target + Environment.NewLine + details);
			}
		}
		catch (Exception error)
		{
			if (!lifetime.IsCancellationRequested)
			{
				string text = ((session == null) ? "" : (session.CertificateReport ?? ""));
				ShowResult(title + "失败。" + ConnectionError(error) + ((target.Length == 0) ? "" : (Environment.NewLine + target)) + ((text.Length == 0) ? "" : (Environment.NewLine + text)));
				if (certificate.Text.Length == 0)
				{
					certificateInfo.Text = "自动核对模式\u3000" + target + Environment.NewLine + ((text.Length > 0) ? text : "本次操作未取得门户证书。");
				}
			}
		}
		finally
		{
			session?.Dispose();
			if (!base.IsDisposed)
			{
				SetBusy(value: false);
			}
		}
	}

	private static string ConnectionError(Exception error)
	{
		if (error is OperationCanceledException)
		{
			return "连接超时或已取消。请检查门户开关和本机端口。";
		}
		if (error is HttpRequestException)
		{
			return "连接失败。请核对本机端口和 HTTPS 证书。 " + error.GetBaseException().Message;
		}
		return error.Message;
	}

	private string SaveExportedCertificate(byte[] der)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog();
		saveFileDialog.Title = "保存本机门户公有证书";
		saveFileDialog.FileName = "DevicePortal.cer";
		saveFileDialog.InitialDirectory = SuggestedFolder();
		saveFileDialog.Filter = "DER 公有证书 (*.cer)|*.cer";
		saveFileDialog.DefaultExt = "cer";
		saveFileDialog.AddExtension = true;
		using SaveFileDialog saveFileDialog2 = saveFileDialog;
		if (saveFileDialog2.ShowDialog(this) != DialogResult.OK)
		{
			return "已读取门户证书，用户取消了保存。";
		}
		WriteCertificate(saveFileDialog2.FileName, der);
		SetCertificate(saveFileDialog2.FileName);
		return "证书已导出并选中。" + Environment.NewLine + saveFileDialog2.FileName;
	}

	private static void WriteCertificate(string path, byte[] der)
	{
		string text = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".cer");
		try
		{
			File.WriteAllBytes(text, der);
			PortalTls.LoadPin(text);
			if (File.Exists(path))
			{
				File.Replace(text, path, null);
			}
			else
			{
				File.Move(text, path);
			}
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	private void Save()
	{
		string origin = address.Text.Trim();
		if (usePortal.Checked)
		{
			using (new PortalSession(origin, user.Text, password.Text, certificate.Text))
			{
			}
		}
		bool keep = SameAccount();
		options.Apply(usePortal.Checked, origin, user.Text, password.Text, certificate.Text,
			keep && options.RememberPassword, keep ? options.PeerSha256 : "");
		base.DialogResult = DialogResult.OK;
	}
}
