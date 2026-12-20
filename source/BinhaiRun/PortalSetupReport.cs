using System;
using System.Collections.Generic;

namespace BinhaiRun;

internal sealed class PortalSetupReport
{
	public string Status { get; set; }

	public int Code { get; set; }

	public string Stage { get; set; }

	public string Message { get; set; }

	public string Details { get; set; }

	public string Source { get; set; }

	public string CapabilityState { get; set; }

	public string CapabilityEvidence { get; set; }

	public string PortalAddress { get; set; }

	public string ServiceState { get; set; }

	public string NativeCode { get; set; }

	public string Build { get; set; }

	public string Architecture { get; set; }

	public string StartType { get; set; }

	public string[] Actions { get; set; }

	public bool RestartRequired { get; set; }

	public bool DeveloperMode { get; set; }

	public bool PortReachable { get; set; }

	internal string Describe()
	{
		List<string> list = new List<string>();
		list.Add(Message);
		List<string> list2 = list;
		if (!string.IsNullOrEmpty(CapabilityState))
		{
			list2.Add("开发者组件\u3000" + StateText(CapabilityState));
		}
		if (!string.IsNullOrEmpty(ServiceState))
		{
			list2.Add("设备门户服务\u3000" + StateText(ServiceState) + (string.IsNullOrEmpty(StartType) ? "" : ("（" + StateText(StartType) + "）")));
		}
		if (!string.IsNullOrEmpty(PortalAddress) && !Message.Contains(PortalAddress))
		{
			list2.Add("本机 HTTPS 地址\u3000" + PortalAddress);
		}
		if (!string.IsNullOrEmpty(Source))
		{
			list2.Add("使用的组件源\u3000" + Source);
		}
		if (!string.IsNullOrEmpty(CapabilityEvidence))
		{
			list2.Add("组件状态依据\u3000" + CapabilityEvidence);
		}
		if (Actions != null)
		{
			list2.AddRange(Actions);
		}
		if (!string.IsNullOrEmpty(Build))
		{
			list2.Add("Windows 版本\u3000" + Build + " " + Architecture);
		}
		list2.Add("返回码\u3000" + Code + (string.IsNullOrEmpty(NativeCode) ? "" : ("\u3000DISM " + NativeCode)));
		return string.Join(Environment.NewLine, list2);
	}

	private static string StateText(string value)
	{
		switch (value)
		{
		case "Installed":
			return "已安装";
		case "NotPresent":
		case "Missing":
		case "Removed":
			return "未安装";
		case "InstallPending":
			return "等待重启完成安装";
		case "UninstallPending":
			return "等待重启完成卸载";
		case "Staged":
			return "已暂存，等待安装";
		case "Running":
			return "运行中";
		case "Stopped":
			return "已停止";
		case "StartPending":
			return "正在启动";
		case "StopPending":
			return "正在停止";
		case "Automatic":
			return "自动启动";
		case "Manual":
			return "手动启动";
		case "Disabled":
			return "已禁用";
		case "Unknown":
			return "尚未确认";
		default:
			return value;
		}
	}

	internal static PortalSetupReport Failure(string stage, string message)
	{
		PortalSetupReport portalSetupReport = new PortalSetupReport();
		portalSetupReport.Status = "Error";
		portalSetupReport.Code = 1;
		portalSetupReport.Stage = stage;
		portalSetupReport.Message = message;
		return portalSetupReport;
	}
}
