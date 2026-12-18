import SwiftUI
import AVFoundation
import Combine

// The player only receives the project file returned by the editor's checked preview.
@MainActor struct IncidentVideoView: View {
    @Environment(\.scenePhase) private var scene
    @StateObject private var playback: Playback
    @State private var scrub: Double?

    init(url: URL) {
        _playback = StateObject(wrappedValue: Playback(url: url))
    }

    var body: some View {
        VStack(spacing: 0) {
            if playback.failed {
                ContentUnavailableView("本机无法播放此视频", systemImage: "video.slash",
                    description: Text("请核对视频格式和原件。已归档的文件可返回事件导出。"))
            } else {
                Picture(player: playback.player)
                    .background(.black)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .overlay {
                        if !playback.ready || playback.transport == .waitingToPlayAtSpecifiedRate {
                            ProgressView("正在加载视频…").padding().background(.regularMaterial, in: RoundedRectangle(cornerRadius: 12))
                        }
                    }
                if playback.ready {
                    VStack(spacing: 4) {
                        if playback.duration > 0 {
                            Slider(value: Binding(get: { scrub ?? min(playback.elapsed, playback.duration) },
                                                  set: { scrub = $0 }),
                                   in: 0...playback.duration, onEditingChanged: { editing in
                                if !editing, let scrub {
                                    playback.seek(scrub)
                                    self.scrub = nil
                                }
                            })
                            .accessibilityLabel("视频位置")
                            .accessibilityValue(clock(scrub ?? playback.elapsed))
                            .accessibilityIdentifier("incident.video-position")
                        }
                        ViewThatFits(in: .horizontal) {
                            HStack { controls }.fixedSize(horizontal: true, vertical: false)
                            VStack(spacing: 0) { controls }
                        }
                    }
                    .padding(.horizontal).padding(.top, 6).background(MobileStyle.fieldSurface)
                }
            }
        }
        .onDisappear { playback.player.pause() }
        .onChange(of: scene) { _, phase in if phase != .active { playback.player.pause() } }
    }

    @ViewBuilder private var controls: some View {
        Button(action: playback.toggle) {
            Label(playback.transport == .paused ? (playback.finished ? "重播" : "播放") : "暂停",
                  systemImage: playback.transport == .paused ? "play.fill" : "pause.fill").frame(minHeight: 44)
        }
        .accessibilityIdentifier("incident.video-toggle")
        let total = playback.duration > 0 ? " / " + clock(playback.duration) : ""
        Text(clock(scrub ?? playback.elapsed) + total)
            .monospacedDigit().padding(.horizontal, 12).accessibilityIdentifier("incident.video-clock")
    }

    private func clock(_ value: Double) -> String {
        guard value.isFinite, value >= 0, value < Double(Int.max) else { return "--:--" }
        let s = Int(value)
        return s >= 3600 ? String(format: "%ld:%02ld:%02ld", s / 3600, (s / 60) % 60, s % 60)
                         : String(format: "%02ld:%02ld", s / 60, s % 60)
    }

    private struct Picture: UIViewRepresentable {
        let player: AVPlayer
        final class Surface: UIView {
            override class var layerClass: AnyClass { AVPlayerLayer.self }
            var video: AVPlayerLayer { layer as! AVPlayerLayer }
        }
        func makeUIView(context: Context) -> Surface {
            let view = Surface()
            view.video.videoGravity = .resizeAspect
            view.video.player = player
            return view
        }
        func updateUIView(_ view: Surface, context: Context) {}
        static func dismantleUIView(_ view: Surface, coordinator: ()) { view.video.player = nil }
    }

    @MainActor private final class Playback: ObservableObject {
        let player: AVPlayer
        @Published private(set) var transport = AVPlayer.TimeControlStatus.paused
        @Published private(set) var ready = false
        @Published private(set) var failed = false
        @Published private(set) var finished = false
        @Published private(set) var elapsed = 0.0
        @Published private(set) var duration = 0.0
        private var observation: Any?
        private var subscriptions = Set<AnyCancellable>()

        init(url: URL) {
            let asset = AVURLAsset(url: url, options: [AVURLAssetAllowsCellularAccessKey: false])
            let item = AVPlayerItem(asset: asset)
            player = AVPlayer(playerItem: item)
            player.allowsExternalPlayback = false
            item.publisher(for: \.status).receive(on: DispatchQueue.main).sink { [weak self] status in
                self?.ready = status == .readyToPlay
                self?.failed = status == .failed
            }.store(in: &subscriptions)
            item.publisher(for: \.duration).receive(on: DispatchQueue.main).sink { [weak self] time in
                self?.duration = time.seconds.isFinite && time.seconds > 0 ? time.seconds : 0
            }.store(in: &subscriptions)
            player.publisher(for: \.timeControlStatus).receive(on: DispatchQueue.main).sink { [weak self] state in
                self?.transport = state
            }.store(in: &subscriptions)
            NotificationCenter.default.publisher(for: AVPlayerItem.didPlayToEndTimeNotification, object: item)
                .receive(on: DispatchQueue.main).sink { [weak self] _ in self?.finished = true }.store(in: &subscriptions)
            NotificationCenter.default.publisher(for: AVPlayerItem.failedToPlayToEndTimeNotification, object: item)
                .receive(on: DispatchQueue.main).sink { [weak self] _ in self?.failed = true }.store(in: &subscriptions)
            observation = player.addPeriodicTimeObserver(forInterval: CMTime(value: 1, timescale: 4), queue: .main) { [weak self] time in
                guard time.seconds.isFinite else { return }
                Task { @MainActor [weak self] in self?.elapsed = max(0, time.seconds) }
            }
        }

        func seek(_ seconds: Double) {
            guard seconds.isFinite, seconds >= 0 else { return }
            finished = false
            player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero)
        }

        func toggle() {
            if transport != .paused { player.pause(); return }
            if finished { seek(0) }
            player.play()
        }

        deinit { if let observation { player.removeTimeObserver(observation) } }
    }
}
