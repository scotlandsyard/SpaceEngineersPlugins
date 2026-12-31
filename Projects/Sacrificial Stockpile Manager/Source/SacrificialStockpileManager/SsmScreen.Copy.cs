using System;
using System.Text;
using Sandbox.Graphics.GUI;

namespace SacrificialStockpileManager;

// Copy settings and Paste settings (Overview rows): one grid's settings in a file, to put on a rebuilt copy of it.
public partial class SsmScreen
{
	private void CopyGridSettings()
	{
		Construct live = Live;
		if (live == null || Grid?.DockedTo != null)
		{
			ShowMessage("Copy settings needs the grid loaded, and not docked to another one (copy that one instead).", WarningColor);
			return;
		}
		int blocks = Store.CopySettings(live);
		if (blocks < 0)
		{
			ShowMessage("Couldn't save the copy; see the game log.", WarningColor);
			return;
		}
		ShowMessage($"Copied the settings of {live.MainGrid.CustomName}: {blocks} block(s) and the grid settings. Paste settings puts them on any grid built from the same blueprint, in any world.", GoodColor);
	}

	private void PasteGridSettings()
	{
		Construct live = Live;
		if (live == null || Grid?.DockedTo != null)
		{
			ShowMessage("Paste settings needs the grid loaded, and not docked to another one.", WarningColor);
			return;
		}
		SettingsCopy copy = Store.CopiedSettings();
		if (copy == null)
		{
			ShowMessage("Nothing copied yet: use Copy settings on a grid first.", WarningColor);
			return;
		}
		string when = Displays.Ago(copy.SavedUtc);
		StringBuilder text = new StringBuilder($"Put the settings copied from {copy.GridName} ({when}) on {live.MainGrid.CustomName}?\n\nEach block's settings go onto the block in the same place (same grid, same position, same block type), replacing what that block has now. The grid settings (automation, quotas, refinery priority and the rest) replace this grid's. Blocks that aren't in the same place are left as they are.");
		MyGuiSandbox.AddScreen(MyGuiSandbox.CreateMessageBox(MyMessageBoxStyleEnum.Info, MyMessageBoxButtonsType.YES_NO, messageCaption: new StringBuilder("Paste settings"), messageText: text, callback: answer =>
		{
			if (answer != MyGuiScreenMessageBox.ResultEnum.YES)
			{
				return;
			}
			int pasted = Store.PasteSettings(live, copy, out int total);
			string line = $"Pasted settings from {copy.GridName}: {pasted} of {total} block(s) found their place{(copy.Grid != null ? ", grid settings replaced" : "")}";
			live.AddLog(line);
			Session?.RunNow(live);
			ShowMessage(line + ".", pasted < total ? WarningColor : GoodColor);
			_rowsSignature = null;
			RefreshAll();
		}));
	}
}
