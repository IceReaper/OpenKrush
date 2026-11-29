// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OpenRA.Mods.Common.ShroudPerformance;

public sealed class GeometryTemplate
{
	public readonly PPos[] Disk;

	public readonly PPos[][] Shapes = new PPos[9][];

	public GeometryTemplate(PPos[] disk)
	{
		Disk = disk;
		Shapes[4] = disk;
	}

	public PPos[] Shape(int index)
	{
		PPos[] array = Volatile.Read(ref Shapes[index]);
		if (array != null)
		{
			return array;
		}
		int num = index / 3 - 1;
		int num2 = index % 3 - 1;
		HashSet<PPos> hashSet = new HashSet<PPos>(Disk);
		PPos[] disk = Disk;
		for (int i = 0; i < disk.Length; i++)
		{
			PPos pPos = disk[i];
			hashSet.Add(new PPos(pPos.U + num, pPos.V + num2));
		}
		PPos[] value = hashSet.ToArray();
		Interlocked.CompareExchange(ref Shapes[index], value, null);
		return Volatile.Read(ref Shapes[index]);
	}
}
