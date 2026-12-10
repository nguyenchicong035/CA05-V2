using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SysInfoWpf.Services;

namespace SysInfoWpf.Views.Partition;

public sealed class CheckFsDialog : PDialog
{
	private readonly char _l;

	private readonly RadioButton _only = new RadioButton
	{
		Content = "Chỉ kiểm tra (không sửa lỗi)",
		IsChecked = true,
		GroupName = "chk",
		Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
	};

	private readonly RadioButton _fix = new RadioButton
	{
		Content = "Kiểm tra và sửa lỗi phát hiện",
		GroupName = "chk",
		Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
	};

	private readonly TextBox _out = new TextBox
	{
		IsReadOnly = true,
		Height = 240.0,
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		TextWrapping = TextWrapping.Wrap,
		FontFamily = new FontFamily("Consolas"),
		FontSize = 12.0,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly bool _sys;

	public CheckFsDialog(Window owner, char letter, bool systemDrive)
		: base(owner, "Kiểm tra hệ thống tệp " + letter + ":", "Bắt đầu", 640.0)
	{
		_l = letter;
		_sys = systemDrive;
		SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
		RadioButton[] array = new RadioButton[2] { _only, _fix };
		foreach (RadioButton radioButton in array)
		{
			radioButton.SetResourceReference(Control.ForegroundProperty, "TextBrush");
			Body.Children.Add(radioButton);
		}
		Body.Children.Add(_out);
		Cancel.Content = "Đóng";
	}

	protected override bool Validate()
	{
		bool valueOrDefault = _fix.IsChecked == true;
		string input = "";
		if (valueOrDefault)
		{
			if (_sys)
			{
				if (!PMsg.Ask(this, "Ổ " + _l + ": đang chạy Windows - không sửa ngay được. Lên lịch kiểm tra và sửa vào lần khởi động lại tới?", Title))
				{
					return false;
				}
				input = "Y\r\n";
			}
			else
			{
				MessageBoxResult messageBoxResult = PMsg.YesNoCancel(this, "Nếu ổ " + _l + ": đang được chương trình khác mở, cần NGẮT ổ để sửa (các chương trình đó có thể mất dữ liệu chưa lưu).\nCó: buộc ngắt và sửa ngay · Không: lên lịch sửa khi khởi động lại", Title);
				if (messageBoxResult == MessageBoxResult.Cancel)
				{
					return false;
				}
				input = ((messageBoxResult == MessageBoxResult.Yes) ? "Y\r\n" : "N\r\nY\r\n");
			}
		}
		Ok.IsEnabled = false;
		_out.Text = "Đang chạy chkdsk " + _l + ":" + (valueOrDefault ? " /f" : "") + " ...\n";
		string args = _l + ":" + (valueOrDefault ? " /f" : "");
		Task.Run(() =>
		{
			try
			{
				using Process process = Process.Start(new ProcessStartInfo("chkdsk.exe", args)
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardInput = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				});
				if (input.Length > 0)
				{
					process.StandardInput.Write(input);
				}
				process.StandardInput.Close();
				Task<string> task = process.StandardError.ReadToEndAsync();
				string o = process.StandardOutput.ReadToEnd() + task.GetAwaiter().GetResult();
				process.WaitForExit();
				int exitCode = process.ExitCode;
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (IsLoaded)
					{
						TextBox textBox = _out;
						textBox.Text = textBox.Text + o + "\n(mã kết thúc " + exitCode + ")";
						_out.ScrollToEnd();
						Ok.IsEnabled = true;
					}
				}));
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Exception ex3 = ex2;
				Diag.Silent("CheckFsDialog.Chkdsk", ex3);
				Dispatcher.BeginInvoke((Action)(() =>
				{
					if (IsLoaded)
					{
						TextBox textBox = _out;
						textBox.Text = textBox.Text + PDialog.L("Lỗi: ", "Error: ") + Diag.UserReason(ex3);
						Ok.IsEnabled = true;
					}
				}));
			}
		});
		return false;
	}
}
