// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OpenRA.ParallelPerformance;

public sealed class SyncBatch
{
	public SyncGroup[] Groups = new SyncGroup[1024];

	public int Count;

	public int Chunks;

	public int InUse;

	public bool Dirty = true;

	public bool Supported;

	public int BaseHash;

	public int NextIndex;

	public int[] Sums = Array.Empty<int>();

	public int[] ThreadIds = Array.Empty<int>();

	public readonly ParallelOptions Options = new ParallelOptions();

	public readonly Action<int> Run;

	internal Dictionary<uint, (Actor, bool)> round14Changes;

	internal int round14Cold;

	internal int round14Unsafe;

	internal bool round14BaseDirty;

	private int round14ActorCount;

	private int round14RangeStart;

	private int round14RangeCount;

	public SyncBatch()
	{
		Run = RunChunk;
	}

	public void SizeChunks(int count)
	{
		Chunks = count;
		if (Sums.Length < count)
		{
			Sums = new int[count];
			ThreadIds = new int[count];
		}
		Array.Clear(ThreadIds, 0, ThreadIds.Length);
		Options.MaxDegreeOfParallelism = count;
	}

	public void RunChunk(int chunk)
	{
		ThreadIds[chunk] = Environment.CurrentManagedThreadId;
		int start = round14RangeStart + round14RangeCount * chunk / Chunks;
		int end = round14RangeStart + round14RangeCount * (chunk + 1) / Chunks;
		Sums[chunk] = Round14HashRange(start, end);
	}

	internal void Append(Actor.SyncHash[] hashes, int index, int factor)
	{
		if (Count == Groups.Length)
		{
			Array.Resize(ref Groups, Groups.Length * 2);
		}
		Groups[Count++] = new SyncGroup
		{
			Hashes = hashes,
			Index = index,
			Factor = factor
		};
	}

	internal void Round14RefreshBase(World world)
	{
		int num = 0;
		int num2 = 0;
		foreach (Actor actor in world.Actors)
		{
			num2 += num++ * (int)(1 + actor.ActorID) * Sync.HashActor(actor);
		}
		BaseHash = num2;
		round14ActorCount = num;
		round14BaseDirty = false;
	}

	internal void Round14ResetRoster()
	{
		Array.Clear(Groups, 0, Count);
		Count = 0;
		round14Cold = 0;
		round14Unsafe = 0;
	}

	private int Round14Find(uint id)
	{
		int num = 0;
		int num2 = Count;
		while (num < num2)
		{
			int num3 = num + (num2 - num) / 2;
			if (Groups[num3].round14ActorId < id)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3;
			}
		}
		return num;
	}

	private void Round14CountStatus(int status, int change)
	{
		if (status == 0)
		{
			round14Cold += change;
		}
		else if (status < 0)
		{
			round14Unsafe += change;
		}
	}

	internal void Round14SetStatus(int index, int status)
	{
		ref SyncGroup reference = ref Groups[index];
		Round14CountStatus(reference.round14Audit, -1);
		reference.round14Audit = status;
		Round14CountStatus(status, 1);
	}

	internal int Round14SetGroup(uint id, Actor.SyncHash[] hashes, int status)
	{
		int num = ((Count == 0 || Groups[Count - 1].round14ActorId < id) ? Count : Round14Find(id));
		bool flag = num < Count && Groups[num].round14ActorId == id;
		if (!flag && hashes == null)
		{
			return Count;
		}
		if (flag)
		{
			Round14CountStatus(Groups[num].round14Audit, -1);
		}
		if (hashes == null)
		{
			Count--;
			Array.Copy(Groups, num + 1, Groups, num, Count - num);
			Groups[Count] = default;
			return num;
		}
		if (!flag)
		{
			if (Count == Groups.Length)
			{
				Array.Resize(ref Groups, Count * 2);
			}
			Array.Copy(Groups, num, Groups, num + 1, Count - num);
			Count++;
		}
		Groups[num] = new SyncGroup
		{
			Hashes = hashes,
			Factor = (int)(1 + id),
			round14ActorId = id,
			round14Audit = status
		};
		Round14CountStatus(status, 1);
		return num;
	}

	internal void Round14Reindex(int start)
	{
		int num = ((start != 0) ? (Groups[start - 1].Index + Groups[start - 1].Hashes.Length) : 0);
		for (int i = start; i < Count; i++)
		{
			Groups[i].Index = num;
			num += Groups[i].Hashes.Length;
		}
		NextIndex = round14ActorCount + num;
	}

	internal int Round14HashRange(int start, int end)
	{
		int num = 0;
		for (int i = start; i < end; i++)
		{
			ref SyncGroup reference = ref Groups[i];
			int num2 = round14ActorCount + reference.Index;
			Actor.SyncHash[] hashes = reference.Hashes;
			foreach (Actor.SyncHash syncHash in hashes)
			{
				num += num2++ * reference.Factor * syncHash.Hash();
			}
		}
		return num;
	}

	internal int Round14RunRange(int start, int end, int available, ref bool ranParallel)
	{
		int num = end - start;
		int num2 = Math.Min(available, (num + 512 - 1) / 512);
		if (num2 <= 1)
		{
			return Round14HashRange(start, end);
		}
		round14RangeStart = start;
		round14RangeCount = num;
		SizeChunks(num2);
		Parallel.For(0, num2, Options, Run);
		ranParallel = true;
		int num3 = 0;
		for (int i = 0; i < num2; i++)
		{
			num3 += Sums[i];
		}
		return num3;
	}
}
