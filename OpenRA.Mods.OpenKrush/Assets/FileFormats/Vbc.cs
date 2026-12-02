#region Copyright & License Information

/*
 * Copyright 2007-2022 The OpenKrush Developers (see AUTHORS)
 * This file is part of OpenKrush, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

namespace OpenRA.Mods.OpenKrush.Assets.FileFormats;

using Video;

public class Vbc : IVideo
{
	public ushort FrameCount { get; }
	public byte Framerate { get; }
	public ushort Width { get; }
	public ushort Height { get; }
	public byte[]? CurrentFrameData { get; private set; }
	public string? TextData { get; private set; }
	public int CurrentFrameIndex { get; private set; }
	public bool HasAudio => true;
	public byte[] AudioData { get; }
	public int AudioChannels => 1;
	public int SampleBits { get; }
	public int SampleRate { get; }

	private readonly VbcFrame[] frames;
	private readonly VbcFrame[] soundtrackFrames;
	private uint[,] currentFrame;
	private uint[] palette;
	private readonly int stride;

	// The digital releases split each video into the image track and a per-language soundtrack holding the
	// audio and subtitles, both with the same frame count. Without a soundtrack, the video plays as it is.
	public Vbc(Stream stream, Stream? soundtrack = null)
	{
		(this.Width, this.Height, this.SampleBits, this.SampleRate, this.frames) = Vbc.Read(stream);

		var soundtrackFrames = this.frames;

		if (soundtrack != null)
		{
			(_, _, this.SampleBits, this.SampleRate, soundtrackFrames) = Vbc.Read(soundtrack);

			if (soundtrackFrames.Length != this.frames.Length)
				throw new InvalidDataException("Invalid vbc (soundtrack frame count differs)");
		}

		this.FrameCount = (ushort)this.frames.Length;
		this.soundtrackFrames = soundtrackFrames;

		if (this.Width == 640 && this.Height == 240)
		{
			this.Height = 480;
			this.stride = 2;
		}
		else
			this.stride = 1;

		this.currentFrame = new uint[this.Height / this.stride, this.Width];
		this.palette = new uint[256];

		var audio = new MemoryStream();

		foreach (var frame in soundtrackFrames.Where(f => f.Audio != null))
			audio.Write(frame.Audio);

		this.AudioData = audio.ToArray();

		var a = audio.Length / (this.SampleRate * 1 * (this.SampleBits / 8));
		this.Framerate = (byte)(this.FrameCount / a);

		this.Reset();
	}

	private static (ushort Width, ushort Height, int SampleBits, int SampleRate, VbcFrame[] Frames) Read(Stream stream)
	{
		if (stream.ReadASCII(4) != "SIFF")
			throw new InvalidDataException("Invalid vbc (invalid SIFF section)");

		stream.ReadUInt32(); // Length

		if (stream.ReadASCII(4) != "VBV1")
			throw new InvalidDataException("Invalid vbc (not VBV1)");

		if (stream.ReadASCII(4) != "VBHD")
			throw new InvalidDataException("Invalid vbc (not VBHD)");

		stream.ReadUInt32(); // Length
		stream.ReadUInt16(); // Version
		var width = stream.ReadUInt16();
		var height = stream.ReadUInt16();
		stream.ReadUInt32(); // 0
		var frameCount = stream.ReadUInt16();
		var sampleBits = stream.ReadUInt16();
		var sampleRate = stream.ReadUInt16();
		stream.ReadUInt32(); // 0
		stream.ReadUInt32(); // 0
		stream.ReadUInt32(); // 0
		stream.ReadUInt32(); // 0

		if (stream.ReadASCII(4) != "BODY")
			throw new InvalidDataException("Invalid vbc (not BODY)");

		stream.ReadUInt32(); // Length

		var frames = new VbcFrame[frameCount];

		for (var i = 0; i < frameCount; i++)
			frames[i] = new(stream);

		return (width, height, sampleBits, sampleRate, frames);
	}

	public void AdvanceFrame()
	{
		this.CurrentFrameIndex++;
		this.LoadFrame();
	}

	public void Reset()
	{
		this.CurrentFrameIndex = 0;
		this.LoadFrame();
	}

	private void LoadFrame()
	{
		if (this.CurrentFrameIndex == 0)
		{
			this.currentFrame = new uint[this.Height / this.stride, this.Width];
			this.palette = new uint[256];
			this.TextData = "";
		}
		else
		{
			var nextFrame = this.frames[this.CurrentFrameIndex - 1];

			this.currentFrame = nextFrame.ApplyFrame(this.currentFrame, ref this.palette);

			var text = this.soundtrackFrames[this.CurrentFrameIndex - 1].Text;

			if (text != null)
				this.TextData += text;
		}

		// TODO for better performance, we should get rid of this copying as soon we can use non-power-of-2 textures
		this.CurrentFrameData = new byte[Exts.NextPowerOf2(this.Height) * Exts.NextPowerOf2(this.Width) * 4];

		for (var y = 0; y < this.Height / this.stride; y++)
		for (var i = 0; i < this.stride; i++)
		{
			Buffer.BlockCopy(
				this.currentFrame,
				y * this.Width * 4,
				this.CurrentFrameData,
				(y * this.stride + i) * Exts.NextPowerOf2(this.Width) * 4,
				this.Width * 4
			);
		}
	}
}
