// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using OpenRA.Network;
using OpenRA.Support;

namespace OpenRA.Mods.Common.TeamSpawns;

public static class TeamSpawnSeparation
{
	public static int Pick(CPos[] locations, List<int> available, Dictionary<int, Session.Client> occupied, Session.Client client, MersenneTwister random, bool separate)
	{
		if (!separate || occupied.Count == 0)
		{
			return available.Random(random);
		}
		int result = available[0];
		long num = long.MinValue;
		long num2 = long.MaxValue;
		foreach (int item in available)
		{
			long num3 = 0L;
			long num4 = 0L;
			foreach (KeyValuePair<int, Session.Client> item2 in occupied)
			{
				long num5 = (locations[item2.Key - 1] - locations[item - 1]).LengthSquared;
				if (client.Team != 0 && item2.Value.Team == client.Team)
				{
					num4 += num5;
				}
				else
				{
					num3 += num5;
				}
			}
			if (num3 > num || (num3 == num && num4 < num2))
			{
				result = item;
				num = num3;
				num2 = num4;
			}
		}
		return result;
	}
}
