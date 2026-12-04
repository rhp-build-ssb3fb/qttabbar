//    This file is part of QTTabBar, a shell extension for Microsoft
//    Windows Explorer.
//    Copyright (C) 2007-2025  Quizo, Paul Accisano, indiff
//
//    QTTabBar is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    QTTabBar is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with QTTabBar.  If not, see <http://www.gnu.org/licenses/>.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace QTTabBarLib {
    /// <summary>
    /// Out-of-process video playback for the hover preview.
    ///
    /// The preview tooltip lives inside Explorer's process, and starting a media stack there
    /// (WPF MediaElement plus Media Foundation) blocks Explorer's UI thread. mpv.exe ships as a
    /// separate program under Media\ (mpv, GPLv2-or-later; its licence and source offer sit next
    /// to it). It decodes in its own process and draws into a child window of the preview
    /// tooltip, so Explorer owns a window and nothing else. Commands travel over mpv's JSON IPC
    /// named pipe. When Media\mpv.exe is missing or cannot start, the caller keeps the
    /// in-process WPF player.
    /// </summary>
    internal sealed class MpvVideoHost : IDisposable {
        private const string PipePrefix = "qttabbar-mpv-";
        private const uint JobObjectLimitKillOnJobClose = 0x2000;
        private const int JobObjectExtendedLimitInformation = 9;

        private static readonly object staticLock = new object();
        private static bool broken;
        private static IntPtr job;
        private static int counter;

        private readonly object writeLock = new object();
        private Process process;
        private NamedPipeClientStream pipe;
        private Thread reader;
        private volatile bool stopping;

        /// <summary>Media\mpv.exe next to QTTabBar.dll.</summary>
        public static string ExePath {
            get {
                string dir = Path.GetDirectoryName(typeof(MpvVideoHost).Assembly.Location);
                return Path.Combine(Path.Combine(dir, "Media"), "mpv.exe");
            }
        }

        /// <summary>True when the native player can be used at all.</summary>
        public static bool Available {
            get {
                if(broken) return false;
                try {
                    return File.Exists(ExePath);
                }
                catch(Exception) {
                    return false;
                }
            }
        }

        public static void MarkBroken(string reason) {
            broken = true;
            QTUtility2.log("Native player disabled: " + reason);
        }

        public bool IsRunning {
            get {
                try {
                    return process != null && !process.HasExited;
                }
                catch(Exception) {
                    return false;
                }
            }
        }

        /// <summary>
        /// Starts mpv drawing into <paramref name="hwnd"/>. Returns true when the process is up.
        /// Anything that goes wrong after that is mpv's own business and never touches Explorer.
        /// </summary>
        public bool Open(string path, IntPtr hwnd, double volume, bool muted, double speed) {
            Stop();
            try {
                if(!Available || hwnd == IntPtr.Zero) return false;

                int id;
                lock(staticLock) {
                    id = ++counter;
                }
                string pipeName = PipePrefix
                    + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
                    + "-" + id.ToString(CultureInfo.InvariantCulture);

                StringBuilder args = new StringBuilder();
                args.Append("--no-config --no-terminal --no-input-terminal --really-quiet ");
                args.Append("--idle=yes --keep-open=no --osc=yes --hwdec=auto-safe ");
                args.Append("--input-ipc-server=").Append(Quote(@"\\.\pipe\" + pipeName)).Append(' ');
                args.Append("--wid=").Append(hwnd.ToInt64().ToString(CultureInfo.InvariantCulture)).Append(' ');
                args.Append("--volume=").Append(VolumePercent(volume)).Append(' ');
                if(muted) args.Append("--mute=yes ");
                args.Append("--speed=").Append(speed.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ');
                args.Append(Quote(path));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ExePath;
                psi.Arguments = args.ToString();
                psi.WorkingDirectory = Path.GetDirectoryName(ExePath);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                process = Process.Start(psi);
                if(process == null) {
                    MarkBroken("process did not start");
                    return false;
                }
                AssignToJob(process);

                pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
                StartReader();
                QTUtility2.log("Native player started pid=" + process.Id + " path=" + path);
                return true;
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Native player start");
                MarkBroken(e.GetType().Name + ": " + e.Message);
                Stop();
                return false;
            }
        }

        public void Seek(double seconds) {
            if(seconds > 0.25) {
                Send("seek", seconds, "absolute");
            }
        }

        public void Command(params object[] parts) {
            Send(parts);
        }

        private void Send(params object[] parts) {
            try {
                NamedPipeClientStream p = pipe;
                if(p == null || !p.IsConnected) return;
                byte[] data = Encoding.UTF8.GetBytes(JsonCommand(parts));
                lock(writeLock) {
                    p.Write(data, 0, data.Length);
                    p.Flush();
                }
            }
            catch(Exception e) {
                QTUtility2.log("Native player command failed: " + e.Message);
            }
        }

        private void StartReader() {
            NamedPipeClientStream local = pipe;
            reader = new Thread(delegate() {
                try {
                    local.Connect(4000);
                    byte[] buffer = new byte[4096];
                    while(!stopping && local.IsConnected) {
                        int read = local.Read(buffer, 0, buffer.Length);
                        if(read <= 0) break;
                    }
                }
                catch(Exception) {
                    // a closed pipe is normal: it means mpv exited
                }
            });
            reader.IsBackground = true;
            reader.Name = "QTTabBar mpv ipc";
            reader.Start();
        }

        public void Stop() {
            stopping = true;
            try {
                if(process != null && !process.HasExited) {
                    Send("quit");
                    if(!process.WaitForExit(400)) {
                        process.Kill();
                    }
                }
            }
            catch(Exception) {
            }
            try {
                if(pipe != null) pipe.Dispose();
            }
            catch(Exception) {
            }
            pipe = null;
            try {
                if(process != null) process.Dispose();
            }
            catch(Exception) {
            }
            process = null;
            stopping = false;
        }

        public void Dispose() {
            Stop();
        }

        private static int VolumePercent(double volume) {
            double v = Math.Max(0.0, Math.Min(1.0, volume));
            return (int)Math.Round(v * 100.0);
        }

        private static string Quote(string s) {
            return "\"" + s + "\"";
        }

        private static string JsonCommand(object[] parts) {
            StringBuilder sb = new StringBuilder("{\"command\":[");
            for(int i = 0; i < parts.Length; i++) {
                if(i > 0) sb.Append(',');
                object value = parts[i];
                string text = value as string;
                if(text != null) {
                    sb.Append('"').Append(text.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
                }
                else if(value is bool) {
                    sb.Append(((bool)value) ? "true" : "false");
                }
                else {
                    sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                }
            }
            sb.Append("]}\n");
            return sb.ToString();
        }

        /// <summary>
        /// mpv is a child process of Explorer. If Explorer goes away without running our cleanup,
        /// a job object with kill-on-close takes mpv down with it.
        /// </summary>
        private static void AssignToJob(Process p) {
            try {
                lock(staticLock) {
                    if(job == IntPtr.Zero) {
                        job = CreateJobObject(IntPtr.Zero, null);
                        if(job == IntPtr.Zero) return;
                        JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                        info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
                        int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                        IntPtr ptr = Marshal.AllocHGlobal(size);
                        try {
                            Marshal.StructureToPtr(info, ptr, false);
                            SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)size);
                        }
                        finally {
                            Marshal.FreeHGlobal(ptr);
                        }
                    }
                }
                if(job != IntPtr.Zero) {
                    AssignProcessToJobObject(job, p.Handle);
                }
            }
            catch(Exception e) {
                QTUtility2.MakeErrorLog(e, "Native player job");
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string name);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint infoLength);

        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    }
}
