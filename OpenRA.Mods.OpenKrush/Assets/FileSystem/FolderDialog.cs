#region Copyright & License Information

/*
 * Copyright 2007-2026 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Assets.FileSystem;

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// SDL2 has no file dialogs, so the native folder picker is run through the tool each system ships for scripts.
public static class FolderDialog
{
	private static readonly (string File, string[] Arguments)? Command = FolderDialog.FindCommand();

	public static bool IsAvailable => FolderDialog.Command != null;

	// The dialog runs in its own process, so the game keeps rendering meanwhile. onClosed runs on the game thread,
	// with null when the dialog was cancelled.
	public static void Show(Action<string?> onClosed)
	{
		if (FolderDialog.Command is not { } command)
			throw new InvalidOperationException("No folder dialog available.");

		var info = new ProcessStartInfo(command.File)
		{
			RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true
		};

		foreach (var argument in command.Arguments)
			info.ArgumentList.Add(argument);

		Task.Run(
			() =>
			{
				string? path = null;

				try
				{
					using var process = Process.Start(info)!;
					var output = process.StandardOutput.ReadToEnd().Trim();
					process.WaitForExit();

					if (process.ExitCode == 0 && output.Length > 0)
						path = output;
				}
				catch (Exception e)
				{
					Log.Write("debug", $"Folder dialog failed: {e}");
				}

				Game.RunAfterTick(() => onClosed(path));
			}
		);
	}

	private static (string, string[])? FindCommand()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			// The invisible topmost owner keeps the dialog in front of the game window.
			const string Script = "[Console]::OutputEncoding = [Text.Encoding]::UTF8;"
				+ "Add-Type -AssemblyName System.Windows.Forms;"
				+ "$owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true };"
				+ "$dialog = New-Object System.Windows.Forms.FolderBrowserDialog;"
				+ "if ($dialog.ShowDialog($owner) -eq 'OK') { [Console]::Out.Write($dialog.SelectedPath) }";

			return ("powershell", new[] { "-NoProfile", "-STA", "-Command", Script });
		}

		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			return ("osascript", new[] { "-e", "POSIX path of (choose folder)" });

		// Linux desktops ship one of these, depending on the desktop environment.
		var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator);

		bool Exists(string file)
		{
			return paths.Any(directory => File.Exists(Path.Combine(directory, file)));
		}

		if (Exists("zenity"))
			return ("zenity", new[] { "--file-selection", "--directory" });

		if (Exists("kdialog"))
			return ("kdialog", new[] { "--getexistingdirectory", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });

		return null;
	}
}
