// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DIsland.Services;

/// <summary>
/// OpenAI's Whisper, which writes down what it hears, run on this PC by whisper.cpp (both MIT). Downloaded only when the user asks for it,
/// as it's 583 MB. A process of its own, which gives its 1.4 GB of memory back when it ends; it gets the sound through a pipe, so
/// nothing heard is ever written to the disk.
/// </summary>
public static class Whisper
{
    private const string Model = "ggml-large-v3-turbo-q5_0.bin", Program = "whisper-cli.exe";

    private static readonly (string Url, string File, long Size, string Hash)[] Files =
    {
        ("https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip", "whisper-bin-x64.zip", 9_168_428, "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b"),
        ("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + Model, Model, 574_041_195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
    };

    public static long DownloadSize => Files.Sum(f => f.Size);

    private static readonly string Folder =
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_WHISPER") is { Length: > 0 } other ? other :
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Whisper");

    /// <summary>The model is only given its name once it's complete and checked.</summary>
    public static bool Installed => File.Exists(Path.Combine(Folder, Program)) && File.Exists(Path.Combine(Folder, Model));

    /// <summary>Goes on where an earlier download stopped.</summary>
    public static async Task DownloadAsync(IProgress<long> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(Folder);
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"D-Island/{UpdateService.CurrentVersion} (+https://github.com/H7gamer/d-island)");
        long before = 0;
        foreach (var file in Files)
        {
            var path = Path.Combine(Folder, file.File);
            if (!File.Exists(path) && !(file.File.EndsWith(".zip") && File.Exists(Path.Combine(Folder, Program))))
            {
                await FetchAsync(http, file.Url, path + ".part", file.Size, new Progress(n => progress.Report(before + n)), cancel);
                await using (var whole = File.OpenRead(path + ".part"))
                    if (!Convert.ToHexString(await SHA256.HashDataAsync(whole, cancel)).Equals(file.Hash, StringComparison.OrdinalIgnoreCase))
                    {
                        whole.Close();
                        File.Delete(path + ".part");
                        throw new InvalidDataException("the download was damaged");
                    }
                if (file.File.EndsWith(".zip")) await Task.Run(() => Unpack(path + ".part"), cancel);
                else File.Move(path + ".part", path, true);
            }
            before += file.Size;
            progress.Report(before);
        }
    }

    private sealed class Progress(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }

    private static async Task FetchAsync(HttpClient http, string url, string path, long size, IProgress<long> progress, CancellationToken cancel)
    {
        for (var failed = 0; ;)
        {
            var have = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (have > size) File.Delete(path);
            if (have == size) return;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (have is > 0 && have < size) request.Headers.Range = new RangeHeaderValue(have, null);
                using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                silence.CancelAfter(TimeSpan.FromSeconds(30));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token);
                response.EnsureSuccessStatusCode();
                var goesOn = response.StatusCode == HttpStatusCode.PartialContent;
                await using var from = await response.Content.ReadAsStreamAsync(silence.Token);
                await using var to = new FileStream(path, goesOn ? FileMode.Append : FileMode.Create, FileAccess.Write);
                var buffer = new byte[256 * 1024];
                for (var (at, said) = (goesOn ? have : 0, 0L); ;)
                {
                    silence.CancelAfter(TimeSpan.FromSeconds(30));
                    var read = await from.ReadAsync(buffer, silence.Token);
                    if (read == 0)
                    {
                        if (at < size) throw new IOException("the connection ended early");
                        break;
                    }
                    if ((at += read) > size) throw new InvalidDataException("the file isn't the expected one");
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel);
                    failed = 0;
                    if (at - said > 2_000_000 || at == size) progress.Report(said = at);
                }
            }
            catch (Exception ex) when (!cancel.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException && ex is not InvalidDataException)
            {
                cancel.ThrowIfCancellationRequested();
                if (++failed > 5) throw;
                await Task.Delay(TimeSpan.FromSeconds(3 * failed), cancel);
            }
        }
    }

    /// <summary>Only what listening needs, not the other programs in there.</summary>
    private static void Unpack(string zip)
    {
        using (var archive = ZipFile.OpenRead(zip))
            foreach (var entry in archive.Entries.OrderBy(e => e.Name == Program)) // the program last: with it, all of them are there
                if (entry.Name is Program or "whisper.dll" || entry.Name.StartsWith("ggml") && entry.Name.EndsWith(".dll"))
                    entry.ExtractToFile(Path.Combine(Folder, entry.Name), true);
        File.Delete(zip);
    }

    public static void Remove()
    {
        if (!Directory.Exists(Folder)) return;
        foreach (var file in Directory.GetFiles(Folder).Where(f => Path.GetFileName(f) is Program or "whisper.dll" or Model || Path.GetFileName(f).StartsWith("ggml") || f.EndsWith(".part"))) File.Delete(file);
    }

    /// <summary>Whether there's memory for it now. Without, the whole PC would slow down.</summary>
    public static bool HasRoom()
    {
        var state = new MemoryState { Length = (uint)Marshal.SizeOf<MemoryState>() };
        return GlobalMemoryStatusEx(ref state) && state.FreeRam > 400UL << 20 && state.FreeCommit > 2500UL << 20;
    }

    /// <summary>The words in at most half a minute of sound (16 kHz, one channel); null if it failed. Takes about 40 s on an older laptop, at low priority.</summary>
    public static async Task<string?> HearAsync(short[] sound, string language, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(Path.Combine(Folder, Program))
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Folder,
        };
        foreach (var argument in new[] { "-m", Path.Combine(Folder, Model), "-f", "-", "-l", language, "-t", Math.Clamp(Environment.ProcessorCount / 2, 1, 4).ToString(), "-mc", "0", "-np", "-nt", "-otxt" }) // without the last, it prints nothing for sound from a pipe
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        using var tied = new Tied(process);
        using var time = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        time.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
            var (said, errors) = (process.StandardOutput.ReadToEndAsync(time.Token), process.StandardError.ReadToEndAsync(time.Token));
            await using (var pipe = process.StandardInput.BaseStream) await pipe.WriteAsync(Wav(sound), time.Token);
            await process.WaitForExitAsync(time.Token);
            await errors;
            return process.ExitCode == 0 ? (await said).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or Win32Exception or InvalidOperationException)
        {
            try { process.Kill(); }
            catch (Exception gone) when (gone is InvalidOperationException or Win32Exception) { }
            cancel.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static byte[] Wav(short[] sound)
    {
        var bytes = new byte[44 + sound.Length * 2];
        using var to = new BinaryWriter(new MemoryStream(bytes));
        to.Write("RIFF"u8); to.Write(bytes.Length - 8); to.Write("WAVEfmt "u8); to.Write(16); to.Write((short)1); to.Write((short)1);
        to.Write(LyricModel.Rate); to.Write(LyricModel.Rate * 2); to.Write((short)2); to.Write((short)16); to.Write("data"u8); to.Write(sound.Length * 2);
        Buffer.BlockCopy(sound, 0, bytes, 44, sound.Length * 2);
        return bytes;
    }

    /// <summary>Ends the process when the island ends, even if it crashes.</summary>
    private sealed class Tied : IDisposable
    {
        private readonly IntPtr _job = CreateJobObject(IntPtr.Zero, null);

        public Tied(Process process)
        {
            const int Limits = 9, KillOnClose = 0x2000;
            var limits = new JobLimits { Flags = KillOnClose };
            if (_job != IntPtr.Zero && SetInformationJobObject(_job, Limits, ref limits, Marshal.SizeOf<JobLimits>())) AssignProcessToJobObject(_job, process.Handle);
        }

        public void Dispose() => CloseHandle(_job);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public long ProcessTime, JobTime;
        public int Flags;
        public nuint LeastMemory, MostMemory;
        public int Processes;
        public nuint Affinity;
        public int Priority, Scheduling;
        public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryState // MEMORYSTATUSEX
    {
        public uint Length, Load;
        public ulong Ram, FreeRam, Commit, FreeCommit, Virtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryState state);
}
