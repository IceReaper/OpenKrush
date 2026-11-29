#region Copyright & License Information
/*
 * Copyright 2007-2021 The OpenRA Developers (see AUTHORS)
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BeaconLib;
using OpenRA.Network;
using OpenRA.Server;
using OpenRA.Support;
using S = OpenRA.Server.Server;

namespace OpenRA.Mods.Common.Server
{
	public class MasterServerPinger : ServerTrait, ITick, INotifyServerStart, INotifyServerShutdown, INotifySyncLobbyInfo, IStartGame, IEndGame
	{
		// 3 minutes (in milliseconds). Server has a 5 minute TTL for games, so give ourselves a bit of leeway.
		const int MasterPingInterval = 60 * 3 * 1000;

		// 1 second (in milliseconds) minimum delay between pings
		const int RateLimitInterval = 1000;

		static readonly Beacon LanGameBeacon;
		static readonly Dictionary<int, string> MasterServerErrors = new Dictionary<int, string>()
		{
			{ 1, "Server port is not accessible from the internet." },
			{ 2, "Server name contains a blacklisted word." }
		};

		long lastPing = 0;
		long lastChanged = 0;
		bool isInitialPing = true;

		volatile bool isBusy;
		readonly Queue<string> masterServerMessages = new Queue<string>();

		static MasterServerPinger()
		{
			try
			{
				LanGameBeacon = new Beacon("OpenRALANGame", (ushort)new Random(DateTime.Now.Millisecond).Next(2048, 60000));
			}
			catch (Exception ex)
			{
				Log.Write("server", "BeaconLib.Beacon: " + ex.Message);
			}
		}

		public void Tick(OpenRA.Server.Server server)
		{
			bool advertiseOnline = server.Settings.AdvertiseOnline;
			bool flag = round17LanActive;
			if (advertiseOnline | flag)
			{
				if (Game.RunTime - lastChanged > 180000)
				{
					lastChanged = Game.RunTime;
				}

				if (!isBusy && ((lastChanged > lastPing && Game.RunTime - lastPing > 1000) || (advertiseOnline && isInitialPing) || (flag && !round17LanAnnounced)))
				{
					GameServer gameServer = new GameServer(server);
					if (advertiseOnline)
					{
						UpdateMasterServer(server, gameServer.ToPOSTData(lanGame: false));
					}

					if (flag)
					{
						LanGameBeacon.BeaconData = gameServer.ToPOSTData(lanGame: true);
						round17LanAnnounced = true;
					}

					lastPing = Game.RunTime;
				}
			}

			lock (masterServerMessages)
			{
				while (masterServerMessages.Count > 0)
				{
					server.SendMessage(masterServerMessages.Dequeue());
				}
			}
		}

		void INotifyServerStart.ServerStarted(OpenRA.Server.Server server)
		{
			if (server.Type != ServerType.Local && LanGameBeacon != null)
			{
				LanGameBeacon.Start();
				round17LanAnnounced = false;
				round17LanActive = true;
			}
		}

		void INotifyServerShutdown.ServerShutdown(OpenRA.Server.Server server)
		{
			round17LanActive = false;
			if (server.Settings.AdvertiseOnline)
			{
				GameServer gameServer = new GameServer(server);
				UpdateMasterServer(server, gameServer.ToPOSTData(lanGame: false));
			}

			LanGameBeacon?.Stop();
		}

		public void LobbyInfoSynced(S server)
		{
			lastChanged = Game.RunTime;
		}

		public void GameStarted(S server)
		{
			lastChanged = Game.RunTime;
		}

		public void GameEnded(OpenRA.Server.Server server)
		{
			round17LanActive = false;
			LanGameBeacon?.Stop();
			lastChanged = Game.RunTime;
		}

		void UpdateMasterServer(S server, string postData)
		{
			isBusy = true;

			Task.Run(async () =>
			{
				try
				{
					var endpoint = server.ModData.Manifest.Get<WebServices>().ServerAdvertise;

					var client = HttpClientFactory.Create();
					var response = await client.PostAsync(endpoint, new StringContent(postData));

					var masterResponseText = await response.Content.ReadAsStringAsync();

					if (isInitialPing)
					{
						Log.Write("server", "Master server: " + masterResponseText);
						var errorCode = 0;
						var errorMessage = string.Empty;

						if (!string.IsNullOrWhiteSpace(masterResponseText))
						{
							var regex = new Regex(@"^\[(?<code>-?\d+)\](?<message>.*)");
							var match = regex.Match(masterResponseText);
							errorMessage = match.Success && int.TryParse(match.Groups["code"].Value, out errorCode) ?
								match.Groups["message"].Value.Trim() : "Failed to parse error message";
						}

						isInitialPing = false;
						lock (masterServerMessages)
						{
							masterServerMessages.Enqueue("Master server communication established.");
							if (errorCode != 0)
							{
								// Hardcoded error messages take precedence over the server-provided messages
								if (!MasterServerErrors.TryGetValue(errorCode, out var message))
									message = errorMessage;

								masterServerMessages.Enqueue("Warning: " + message);

								// Positive error codes indicate errors that prevent advertisement
								// Negative error codes are non-fatal warnings
								if (errorCode > 0)
									masterServerMessages.Enqueue("Game has not been advertised online.");
							}
						}
					}
				}
				catch (Exception ex)
				{
					Log.Write("server", ex.ToString());
					lock (masterServerMessages)
						masterServerMessages.Enqueue("Master server communication failed.");
				}

				isBusy = false;
			});
		}

		private bool round17LanActive;

		private bool round17LanAnnounced;
	}
}
