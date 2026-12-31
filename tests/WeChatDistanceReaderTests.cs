// Compile with source/BinhaiRun/WeChatDistanceReader.cs and WeChatPauseGuard.cs
// using the desktop project's UI Automation references. No window is accessed.
using System;
using System.Collections.Generic;
using System.Threading;
using BinhaiRun;

internal static class WeChatDistanceReaderTests
{
	private static void Check(bool passed, string name)
	{
		if (!passed) throw new Exception(name);
	}

	private static List<string> Running(string km) => new List<string>
	{
		"地图", "00′00″", "平均配速", "0:00:03", "用时", km, "公里数",
		"本跑区为自由打卡模式，可自行安排顺序经过所有打卡点",
		"海南校区滨海体育场打卡点2（距你88.6米）", "已打卡",
		"海南校区滨海体育场打卡点4（距你42.7米）", "已打卡", "长按暂停"
	};

	private static bool CanPause(List<string> labels) =>
		WeChatDistanceReader.CanPause(labels, labels, WeChatDistanceReader.Parse(labels) ?? 0,
			WeChatDistanceReader.Checkpoints(labels).Key);

	private static void ReadTests()
	{
		Check(WeChatDistanceReader.Parse(Running("00.0")) == 0, "fresh run");
		Check(WeChatDistanceReader.Parse(Running("05.5")) == 5.5, "one decimal and leading zero");
		Check(WeChatDistanceReader.Parse(Running("5.52")) == 5.52, "two decimals");
		Check(CanPause(Running("05.1")), "eligible distance");
		Check(CanPause(Running("5.01")), "first eligible distance");
		Check(CanPause(Running("5.99")), "last eligible distance");
		Check(!CanPause(Running("05.0")), "lower boundary");
		Check(!CanPause(Running("06.0")), "upper boundary");
		foreach (string text in new[] { "目标5.5公里", "550", "5.5km", "5:50", "5.50公里/小时", "5.50.0", "5,50", "5.50/公里" })
			Check(!CanPause(Running(text)), "invalid value " + text);
		foreach (string name in new[] { "已暂停", "跑步记录", "历史记录", "开始乐跑", "切换跑区", "跑步提示",
			"成绩合格标准", "公里数", "长按暂停", "结束跑步", "继续跑步" })
		{
			var page = Running("5.5");
			page.Add(name);
			Check(!CanPause(page), "ambiguous state " + name);
		}
		var wrong = Running("05.5");
		wrong.Remove("用时");
		Check(WeChatDistanceReader.Parse(wrong) == null, "missing timer field");
		wrong = Running("05.5");
		wrong[3] = "0:71:02";
		Check(WeChatDistanceReader.Parse(wrong) == null, "invalid elapsed time");
		wrong = Running("05.5");
		wrong.Remove("长按暂停");
		Check(WeChatDistanceReader.Parse(wrong) == null, "no hold action");
		wrong = Running("03.2");
		wrong[1] = "05.5";
		Check(WeChatDistanceReader.Parse(wrong) == 3.2, "do not read the pace");
		wrong = Running("5.5");
		wrong.Insert(6, "88.6米");
		Check(WeChatDistanceReader.Parse(wrong) == null, "distance detached from unit");
		var paused = Running("5.5");
		paused.Add("继续跑步");
		paused.Add("结束跑步");
		Check(!WeChatDistanceReader.IsPaused(paused, 5.5), "mixed controls");
		paused.Remove("长按暂停");
		Check(WeChatDistanceReader.IsPaused(paused, 5.5), "both pause confirmations");
		Check(!WeChatDistanceReader.IsPaused(paused, 5.2), "different session");
		Check(!CanPause(paused), "never press while already paused");
		paused.Remove("结束跑步");
		Check(!WeChatDistanceReader.IsPaused(paused, 5.5), "incomplete confirmation");
	}

	private static void CheckpointTests()
	{
		var points = Running("5.5");
		Check(WeChatDistanceReader.Checkpoints(points).RemainingPoints == 0, "all checked");
		points[11] = "未打卡";
		var status = WeChatDistanceReader.Checkpoints(points);
		Check(status.RemainingPoints == 1 && status.MissingIds == "4" && status.Message.Contains("42.7米"), "missing point");
		Check(!CanPause(points), "no automatic recovery for a missed point");
		points[9] = "未打卡";
		Check(WeChatDistanceReader.Checkpoints(points).MissingIds == "2,4", "multiple missing points");
		points[11] = "尚未打卡";
		Check(WeChatDistanceReader.Checkpoints(points).RemainingPoints == null, "unknown status");
		points = Running("5.5");
		points.RemoveAt(9);
		Check(!CanPause(points), "missing status");
		points = Running("5.5");
		points[10] = points[8];
		Check(!CanPause(points), "duplicate full point name");
		points = Running("5.5");
		points.RemoveRange(8, 2);
		Check(!CanPause(points), "incomplete list");
		points = Running("5.5");
		points[8] = "沙河运动场打卡点1(距你10米)";
		points[10] = "沙河运动场打卡点3(距你102.2米)";
		Check(CanPause(points), "independent of venue and numbering");
	}

	private static void AdditionalVenues()
	{
		var points = Running("5.50");
		points[8] = "临时打卡点2（距你16.1米）";
		points[10] = "临时打卡点1（距你16.4米）";
		var first = WeChatDistanceReader.Checkpoints(points);
		Check(first.RemainingPoints == 0 && first.Key == "临时打卡点1\n临时打卡点2", "Shahe reversed order");
		points.RemoveAt(9);
		var incomplete = WeChatDistanceReader.Checkpoints(points);
		Check(incomplete.RemainingPoints == null && incomplete.Key == first.Key, "missing first status");
		points = Running("5.50");
		points[8] = "田径场南（距你76.6米）";
		points[10] = "田径场西（距你39.9米）";
		Check(CanPause(points), "Xitucheng named checkpoints");
		points[9] = "未打卡";
		var missing = WeChatDistanceReader.Checkpoints(points);
		Check(missing.RemainingPoints == 1 && missing.MissingIds == "田径场南" && missing.Message.Contains("76.6米"),
			"named checkpoint warning");
		points[9] = "已打卡";
		points[8] = "田径场西(距你19.2米)";
		points[10] = "田径场南(距你82.1米)";
		Check(WeChatDistanceReader.Checkpoints(points).Key == missing.Key, "stable key, changed order and distance");
		points[10] = "本跑区为自由打卡模式，可自行安排顺序经过所有打卡点";
		Check(!CanPause(points), "mode description is not a checkpoint");
	}

	private static void RenamedPoints()
	{
		var page = Running("5.40");
		page[8] = "游泳馆旁田径场北邮学生打卡点2（距你53.4米）";
		page[10] = "新场（西侧）（A区）打卡点２（距你 １６．８ 米）";
		var observed = WeChatDistanceReader.Checkpoints(page);
		Check(CanPause(page) && observed.Key.Contains("新场(西侧)(A区)打卡点2") &&
			observed.Key.Contains("游泳馆旁田径场北邮学生打卡点2"), "distinct names with the same number");
		page[11] = "未 打 卡";
		var missing = WeChatDistanceReader.Checkpoints(page);
		Check(missing.RemainingPoints == 1 && missing.MissingIds == "新场(西侧)(A区)打卡点2" &&
			missing.Message.Contains("16.8米") && !CanPause(page), "ambiguous number uses full name");
		page[9] = "未打卡";
		Check(WeChatDistanceReader.Checkpoints(page).RemainingPoints == 2, "same-number missed points");
		page[8] = " 新 场 ( 西 侧 ) (Ａ区) 打卡点2 ( 距 你 20.1 米 )";
		page[9] = "已 打 卡";
		page[10] = "游泳馆旁田径场北邮学生打卡点２(距你1.23公里)";
		page[11] = "已打卡";
		Check(WeChatDistanceReader.CanPause(page, page, 5.40, observed.Key),
			"normalized identity survives order, spacing, width, distance and unit changes");
		page[10] = "新名字打卡点2(距你53.4米)";
		Check(CanPause(page) && !WeChatDistanceReader.CanPause(page, page, 5.40, observed.Key),
			"new name permitted for a new session, rejected during the current run");
		page[10] = "新场（西侧）（A区）打卡点2（距你42米）";
		Check(!CanPause(page), "duplicate full name after normalization");
		page[8] = "自定义（东门）(绿道)（距你5米）";
		page[10] = "广场(南)(距你9.8米)";
		Check(CanPause(page), "arbitrary names without a number");
		page[10] = "广场(南)(距你9.8米)备注";
		Check(!CanPause(page), "distance must end the row");
		page[10] = "(距你9.8米)";
		Check(!CanPause(page), "empty name");
		page[10] = "广场(南)(距你?米)";
		Check(!CanPause(page), "unrecognized distance");
		page[10] = "广场(南)(距你9.8米)已打卡";
		page.RemoveAt(11);
		Check(!CanPause(page), "status must be a separate adjacent label");
	}

	private static void RecheckTests()
	{
		var visible = Running("5.90");
		string key = WeChatDistanceReader.Checkpoints(visible).Key;
		var all = new List<string>(visible);
		all.InsertRange(12, new[] { "海南校区滨海体育场打卡点5(距你30米)", "未打卡" });
		var extra = WeChatDistanceReader.Checkpoints(all);
		Check(extra.RemainingPoints == 1 && extra.MissingIds == "5", "offscreen incomplete checkpoint");
		Check(!WeChatDistanceReader.CanPause(visible, all, 5.90, extra.Key), "reject unchecked offscreen point");
		all[13] = "已打卡";
		Check(WeChatDistanceReader.CanPause(visible, all, 5.90, extra.Key), "all three points checked");
		Check(!WeChatDistanceReader.CanPause(visible, all, 5.90, key), "new checkpoint after trigger");
		Check(!WeChatDistanceReader.CanPause(visible, visible, 5.90, extra.Key), "dropped checkpoint after trigger");
		all.RemoveAt(13);
		Check(!WeChatDistanceReader.CanPause(visible, all, 5.90, extra.Key), "offscreen status unavailable");
		all = new List<string>(visible) { "共3个打卡点" };
		Check(WeChatDistanceReader.Checkpoints(all).RemainingPoints == null, "fewer points than declared");
		var reset = Running("5.10");
		Check(!WeChatDistanceReader.CanPause(reset, reset, 5.90, key), "reset before the first recheck");
		Check(!WeChatDistanceReader.CanPause(reset, reset, 5.90, key, 5.10), "two matching but reset values");
		Check(!WeChatDistanceReader.CanPause(visible, visible, 5.10, key), "sudden increase");
		Check(!WeChatDistanceReader.CanPause(visible, visible, 5.90, key, 5.91), "decrease after first recheck");
		Check(WeChatDistanceReader.CanPause(visible, visible, 5.89, key, 5.90), "consistent rechecks");
	}

	private static void PartialPointsAndRunScope()
	{
		var window = new IntPtr(3);
		var scope = new WeChatDistanceReader.PointScope();
		var page = Running("5.2");
		page.Add("共3个打卡点");
		Check(WeChatDistanceReader.Checkpoints(page, scope, window).RemainingPoints == null, "declared three, only two rows");
		page.RemoveAt(page.Count - 1);
		Check(WeChatDistanceReader.Checkpoints(page, scope, window).RemainingPoints == null, "missing declaration retained");
		Check(WeChatDistanceReader.Checkpoints(page, new WeChatDistanceReader.PointScope(), window).RemainingPoints == 0,
			"new simulation in the same window has its own count");
		page.Add("共4个打卡点");
		Check(WeChatDistanceReader.Checkpoints(page, scope, new IntPtr(4)).RemainingPoints == null,
			"other window cannot replace this run's count");
		page.RemoveAt(page.Count - 1);
		page.InsertRange(12, new[] { "跑道东门(距你21.5米)", "已打卡" });
		Check(WeChatDistanceReader.Checkpoints(page, scope, window).RemainingPoints == 0, "all declared points present");

		foreach (var unknown in new[] { "尚未打卡", "未打卡(待确认)", "", "未知" })
		{
			page = Running("5.20");
			page[9] = "未打卡";
			page[11] = unknown;
			var result = WeChatDistanceReader.Checkpoints(page);
			Check(result.RemainingPoints == null && result.MissingIds == "2" && result.Message.Contains("88.6米") &&
				!result.Message.Contains("42.7米") && !CanPause(page), "one confirmed miss, one uncertain state");
		}
		page.RemoveAt(11);
		var partial = WeChatDistanceReader.Checkpoints(page);
		Check(partial.RemainingPoints == null && partial.MissingIds == "2", "absent second state preserves first miss");
		page[9] = "已打卡";
		Check(WeChatDistanceReader.Checkpoints(page).MissingIds == null, "missing status is not a missed checkpoint");
	}

	private static void StickyEvidence()
	{
		var window = new IntPtr(7);
		foreach (string extra in new[] { "未打卡", "已打卡", "打卡点8", "东侧打卡点9", "新点(距你1米)" })
		{
			var scope = new WeChatDistanceReader.PointScope();
			var partial = Running("5.5");
			partial.Add(extra);
			Check(WeChatDistanceReader.Checkpoints(partial, scope, window).RemainingPoints == null,
				"unpaired row/state " + extra);
			Check(WeChatDistanceReader.Checkpoints(Running("5.5"), scope, window).RemainingPoints == null,
				"cannot lose orphan evidence on refresh " + extra);
		}

		var clock = new WeChatDistanceReader.PointScope();
		var page = Running("5.50");
		WeChatDistanceReader.Checkpoints(page, clock, window);
		Check(clock.Advance(window, page), "first clock");
		Check(!clock.Advance(window, page) && clock.MatchesClock(window, page), "same clock cannot confirm");
		page[3] = "0:00:01";
		Check(!clock.Advance(window, page) && !clock.MatchesClock(window, page), "backward clock");
		page[3] = "0:00:02";
		Check(!clock.Advance(window, page), "failed reads must not reset the clock");
		page[3] = "0:00:04";
		Check(clock.Advance(window, page) && !clock.MatchesClock(new IntPtr(8), page), "advancing original window only");
	}

	private static void ClockTests()
	{
		var first = Running("5.10");
		var current = Running("5.10");
		first[3] = current[3] = "0:59:59";
		Check(WeChatDistanceReader.CompareClocks(first, current) == WeChatDistanceReader.ClockState.Unchanged, "frozen timer");
		current[3] = "1:00:00";
		Check(WeChatDistanceReader.CompareClocks(first, current) == WeChatDistanceReader.ClockState.Advanced, "hour crossover");
		foreach (var invalid in new[] { "0:59:58", "1:00:03", "1:00:61", "x", "" })
		{
			current[3] = invalid;
			Check(WeChatDistanceReader.CompareClocks(first, current) == WeChatDistanceReader.ClockState.Invalid,
				"backward, abrupt or invalid clock");
		}
	}

	private static void ReleaseTests()
	{
		int downs = 0, ups = 0;
		bool Release() { ups++; return true; }
		bool Reject() { downs++; return false; }
		Check(!WeChatDistanceReader.HoldOnce(() => false, Reject, Release, CancellationToken.None), "target mismatch");
		Check(!WeChatDistanceReader.HoldOnce(() => true, Reject, Release, new CancellationToken(true)), "cancel before");
		Check(downs == 0 && ups == 0, "no invalid press");
		Check(!WeChatDistanceReader.HoldOnce(() => true, Reject, Release, CancellationToken.None), "send failure");
		Check(downs == 1 && ups == 1, "release after send failure");
		using var stop = new CancellationTokenSource();
		Check(!WeChatDistanceReader.HoldOnce(() => true, () => { downs++; stop.Cancel(); Check(ups == 2, "released during send"); return true; }, Release, stop.Token),
			"cancel during hold");
		Check(downs == 2 && ups == 2, "release on cancellation");
		try
		{
			WeChatDistanceReader.HoldOnce(() => true, () => throw new InvalidOperationException(), Release, CancellationToken.None);
			throw new Exception("expected an interrupted send");
		}
		catch (InvalidOperationException) { Check(ups == 3, "release on exception"); }
		using var close = new CancellationTokenSource();
		int visits = 0;
		bool CancelWhileHeld()
		{
			if (++visits == 2)
			{
				close.Cancel();
				Check(ups == 4, "release during close");
			}
			return true;
		}
		Check(!WeChatDistanceReader.HoldOnce(CancelWhileHeld, () => true, Release, close.Token) && ups == 4,
			"closing during hold releases exactly once");
	}

	private static int Main()
	{
		ReadTests();
		CheckpointTests();
		AdditionalVenues();
		RenamedPoints();
		RecheckTests();
		PartialPointsAndRunScope();
		StickyEvidence();
		ClockTests();
		ReleaseTests();
		Console.WriteLine("PASS mini program distance, page states, pause and release");
		return 0;
	}
}
