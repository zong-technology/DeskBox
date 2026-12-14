using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DeskBox.Native
{
    // Windows MFPlay renders to an existing child HWND. The caller holds a verified local
    // file open until Shutdown. No codec installation, shell activation or secondary copy.
    internal sealed class LocalVideoPlayer : IDisposable
    {
        internal enum State { Empty, Stopped, Playing, Paused, Shutdown }
        private IMediaPlayer player;
        private long duration;

        // MFP_POSITIONTYPE_100NS is GUID_NULL. The clock is in TimeSpan ticks.
        // MFPlay returns an unsigned duration (uhVal), but seeks with a signed position (hVal).
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct MediaTime
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal ulong Duration;
            [FieldOffset(8)] internal long Ticks;
        }

        [DllImport("mfplay.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int MFPCreateMediaPlayer(string path, bool start, uint options,
            IntPtr callback, IntPtr window, out IMediaPlayer instance);

        internal LocalVideoPlayer(string path, IntPtr window)
        {
            int hr = MFPCreateMediaPlayer(path, true, 0, IntPtr.Zero, window, out player);
            if (hr < 0) { Dispose(); Marshal.ThrowExceptionForHR(hr); }
            if (player == null) throw new COMException("系统视频组件未启动。");
        }

        internal State ReadState(out Size video)
        {
            State state;
            player.GetState(out state);
            video = Size.Empty;
            if (state == State.Playing || state == State.Paused)
            {
                Size aspect;
                player.GetNativeVideoSize(out video, out aspect);
            }
            return state;
        }

        internal void Play(bool restart)
        {
            State state;
            player.GetState(out state);
            if (restart && state != State.Stopped && !TrySeek(0))
            {
                player.Stop();
                state = State.Stopped;
            }
            if (state != State.Playing) player.Play();
        }

        internal void Pause() { player.Pause(); }

        internal bool ReadTiming(out TimeSpan elapsed, out TimeSpan length)
        {
            elapsed = length = TimeSpan.Zero;
            Guid units = Guid.Empty;
            MediaTime time;
            if (duration == 0)
            {
                if (player.GetDuration(ref units, out time) < 0 || time.Type != (ushort)VarEnum.VT_UI8 ||
                    time.Duration == 0 || time.Duration > long.MaxValue) return false;
                duration = (long)time.Duration;
            }
            if (player.GetPosition(ref units, out time) < 0 || time.Type != (ushort)VarEnum.VT_I8 || time.Ticks < 0)
                return false;
            elapsed = TimeSpan.FromTicks(Math.Min(duration, time.Ticks));
            length = TimeSpan.FromTicks(duration);
            return true;
        }

        internal bool TrySeek(double fraction)
        {
            if (duration <= 0 || fraction < 0 || fraction > 1 || double.IsNaN(fraction)) return false;
            Guid units = Guid.Empty;
            var value = new MediaTime { Type = (ushort)VarEnum.VT_I8, Ticks = (long)(fraction * (duration - 1)) };
            return player.SetPosition(ref units, ref value) >= 0;
        }

        internal void Repaint()
        {
            if (player != null) player.UpdateVideo();
        }

        public void Dispose()
        {
            if (player == null) return;
            try { player.Shutdown(); }
            finally { Marshal.ReleaseComObject(player); player = null; }
        }

        // IMFPMediaPlayer in mfplay.h. Keep the native vtable order, including the unused
        // position, audio and effect slots. COM interop converts failing HRESULTs to errors.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A714590A-58AF-430A-85BF-44F5EC838D85")]
        private interface IMediaPlayer
        {
            void Play();
            void Pause();
            void Stop();
            void FrameStep();
            [PreserveSig] int SetPosition(ref Guid format, ref MediaTime position);
            [PreserveSig] int GetPosition(ref Guid format, out MediaTime position);
            [PreserveSig] int GetDuration(ref Guid format, out MediaTime duration);
            void SetRate(float rate);
            void GetRate(out float rate);
            void GetSupportedRates(bool forward, out float slowest, out float fastest);
            void GetState(out State state);
            void CreateMediaItemFromURL(IntPtr url, bool sync, IntPtr context, out IntPtr item);
            void CreateMediaItemFromObject(IntPtr obj, bool sync, IntPtr context, out IntPtr item);
            void SetMediaItem(IntPtr item);
            void ClearMediaItem();
            void GetMediaItem(out IntPtr item);
            void GetVolume(out float volume);
            void SetVolume(float volume);
            void GetBalance(out float balance);
            void SetBalance(float balance);
            void GetMute(out bool mute);
            void SetMute(bool mute);
            void GetNativeVideoSize(out Size video, out Size aspectRatio);
            void GetIdealVideoSize(out Size minimum, out Size maximum);
            void SetVideoSourceRect(IntPtr rect);
            void GetVideoSourceRect(IntPtr rect);
            void SetAspectRatioMode(uint mode);
            void GetAspectRatioMode(out uint mode);
            void GetVideoWindow(out IntPtr window);
            [PreserveSig] int UpdateVideo();
            void SetBorderColor(uint color);
            void GetBorderColor(out uint color);
            void InsertEffect(IntPtr effect, bool optional);
            void RemoveEffect(IntPtr effect);
            void RemoveAllEffects();
            [PreserveSig] int Shutdown();
        }
    }
}
