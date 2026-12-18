import Foundation
import CryptoKit
import ImageIO
import AVFoundation
import UniformTypeIdentifiers

/// Local field originals are independent of the incident sync DTO and AI attachments.
/// All selected bytes pass through the same size, type and integrity checks.
struct IncidentMediaLibrary: Sendable {
    static let maximumBytes: Int64 = 512 * 1024 * 1024
    private static let videos: Set<String> = ["mov", "mp4", "m4v"]
    private static let photos: Set<String> = ["jpg", "jpeg", "png", "heic", "heif"]
    static func isVideo(_ url: URL) -> Bool { videos.contains(url.pathExtension.lowercased()) }

    /// Only remove regular files handed to us by the copy-mode picker in our inbox.
    /// Provider URLs, exports, drafts and archived originals are never cleanup targets.
    static func removePickerCopies(_ urls: [URL]) {
        let manager = FileManager.default
        let temporary = manager.temporaryDirectory.resolvingSymlinksInPath()
        let inbox = manager.urls(for: .documentDirectory, in: .userDomainMask).first?
            .appendingPathComponent("Inbox", isDirectory: true).standardizedFileURL
        for url in urls where url.isFileURL {
            let parent = url.deletingLastPathComponent().resolvingSymlinksInPath()
            let transient = parent.lastPathComponent.hasSuffix("-Inbox") &&
                parent.deletingLastPathComponent().path == temporary.path
            guard transient || parent.path == inbox?.path,
                  let info = try? url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey]),
                  info.isRegularFile == true, info.isSymbolicLink != true else { continue }
            try? manager.removeItem(at: url)
        }
    }

    /// Decode only a viewing copy, after the editing session has checked the original.
    /// Keep camera rotation and cap the longest side even for large panoramas.
    static func photoPreview(_ url: URL) async throws -> CGImage {
        try Task.checkCancellation()
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: 4096
        ]
        guard url.isFileURL, photos.contains(url.pathExtension.lowercased()),
              let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let picture = CGImageSourceCreateThumbnailAtIndex(source, CGImageSourceGetPrimaryImageIndex(source),
                                                                options as CFDictionary) else {
            throw Failure("无法读取照片画面。请核对格式或检查原件是否完整。")
        }
        try Task.checkCancellation()
        return picture
    }

    private let root: URL
    private let projectID: String
    private let incidentID: String

    struct Failure: LocalizedError {
        let errorDescription: String?
        init(_ message: String) { errorDescription = message }
    }

    // The last owner of an uncommitted file removes it, including cancelled picker transfers.
    fileprivate final class Scratch: Sendable {
        let directory: URL
        init() throws {
            directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
            try IncidentMediaLibrary.makeDirectory(directory)
        }
        deinit { try? FileManager.default.removeItem(at: directory) }
    }

    fileprivate struct Entry: Codable, Sendable {
        let name: String
        let digest: String
        let size: Int64
        var valid: Bool {
            let ext = URL(fileURLWithPath: name).pathExtension.lowercased()
            return !name.contains("/") && !name.contains("\\") && !name.hasPrefix(".") &&
                (photos.contains(ext) || videos.contains(ext)) && size > 0 && size <= maximumBytes &&
                digest.utf8.count == 64 && digest.utf8.allSatisfy { (48...57).contains($0) || (97...102).contains($0) }
        }
    }

    struct Asset: Identifiable, Sendable {
        fileprivate let entry: Entry
        fileprivate let url: URL
        fileprivate let scratch: Scratch?
        var id: String { entry.digest }
        var name: String { entry.name }
        var bytes: Int64 { entry.size }
        var video: Bool { IncidentMediaLibrary.isVideo(url) }
        var pending: Bool { scratch != nil }

        func checkedURL() async throws -> URL {
            let checked = try IncidentMediaLibrary.digest(url)
            guard checked.size == bytes && checked.digest == id else {
                throw Failure("原件已变化或损坏，请重新核对文件。")
            }
            return url
        }
    }

    struct Batch: Sendable {
        fileprivate let directory: Scratch
        fileprivate let destination: URL
        fileprivate let previous: Set<String>
    }

    struct Inventory: Equatable, Sendable {
        let photos: Int
        let videos: Int
    }

    init(projectID: String, incidentID: String, storage: URL? = nil) throws {
        guard !projectID.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              !incidentID.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            throw Failure("添加影像前请先选择项目。")
        }
        self.projectID = projectID
        self.incidentID = incidentID
        // Neither a received project ID nor an event ID is a file path.
        let base = try storage ?? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                           appropriateFor: nil, create: true)
        root = base.appendingPathComponent("IncidentMedia-v1", isDirectory: true)
            .appendingPathComponent(Self.hex(SHA256.hash(data: Data(projectID.utf8))), isDirectory: true)
            .appendingPathComponent(Self.hex(SHA256.hash(data: Data(incidentID.utf8))), isDirectory: true)
    }

    private static func makeDirectory(_ url: URL) throws {
        let fm = FileManager.default
        #if os(iOS)
        try fm.createDirectory(at: url, withIntermediateDirectories: true, attributes: [.protectionKey: FileProtectionType.complete])
        var target = url
        var flags = URLResourceValues()
        flags.isExcludedFromBackup = true
        try target.setResourceValues(flags)
        #else
        try fm.createDirectory(at: url, withIntermediateDirectories: true)
        #endif
    }

    private static func hex(_ hash: SHA256.Digest) -> String {
        hash.map { String(format: "%02x", $0) }.joined()
    }

    private static func write(_ data: Data, to url: URL, options: Data.WritingOptions) throws {
        var flags = options
        #if os(iOS)
        // Apply protection to the files themselves, including the atomically replaced index.
        flags.insert(.completeFileProtection)
        #endif
        try data.write(to: url, options: flags)
    }

    private static func fileSize(_ source: URL) throws -> Int64 {
        let info = try source.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey, .isSymbolicLinkKey])
        guard source.isFileURL, info.isRegularFile == true, info.isSymbolicLink != true,
              let size = info.fileSize, size > 0, Int64(size) <= maximumBytes else {
            throw Failure("请选择有效的本机文件，每份原件最多 512 MiB。")
        }
        return Int64(size)
    }

    // Capped, cancellable reads keep video bytes out of the in-memory sync snapshot.
    private static func digest(_ source: URL, copyingTo copy: URL? = nil) throws -> Entry {
        let size = try fileSize(source)
        let input = try FileHandle(forReadingFrom: source)
        defer { try? input.close() }
        var output: FileHandle?
        if let copy {
            try write(Data(), to: copy, options: .withoutOverwriting)
            output = try FileHandle(forWritingTo: copy)
        }
        defer { try? output?.close() }
        var hash = SHA256(), count: Int64 = 0
        while true {
            try Task.checkCancellation()
            guard let data = try input.read(upToCount: 1024 * 1024), !data.isEmpty else { break }
            count += Int64(data.count)
            guard count <= size else { throw Failure("读取期间文件长度发生变化。") }
            hash.update(data: data)
            try output?.write(contentsOf: data)
        }
        try output?.close()
        output = nil
        guard count == size else { throw Failure("读取期间文件不完整。") }
        return Entry(name: source.lastPathComponent, digest: hex(hash.finalize()), size: count)
    }

    static func select(_ source: URL) async throws -> Asset {
        let name = source.lastPathComponent, ext = source.pathExtension.lowercased()
        guard source.isFileURL, !name.hasPrefix("."), !name.contains("/"), !name.contains("\\"),
              videos.contains(ext) || photos.contains(ext) else {
            throw Failure("支持 JPG、PNG、HEIC、HEIF 照片和 MOV、MP4、M4V 视频。")
        }
        let scratch = try Scratch()
        let url = scratch.directory.appendingPathComponent(name)
        let entry = try digest(source, copyingTo: url)
        if videos.contains(ext) {
            let file = try FileHandle(forReadingFrom: url)
            defer { try? file.close() }
            let header = try file.read(upToCount: 8) ?? Data()
            guard header.count == 8, let kind = String(data: header.suffix(4), encoding: .ascii),
                  ["ftyp", "wide", "free", "mdat", "moov"].contains(kind) else {
                throw Failure("无法识别视频容器。")
            }
            let clip = AVURLAsset(url: url, options: [AVURLAssetAllowsCellularAccessKey: false])
            let tracks = try await clip.loadTracks(withMediaType: .video)
            guard !tracks.isEmpty else {
                throw Failure("找不到视频画面，请核对原件。")
            }
        } else {
            guard let image = CGImageSourceCreateWithURL(url as CFURL, nil),
                  CGImageSourceGetCount(image) > 0, let raw = CGImageSourceGetType(image),
                  let type = UTType(raw as String),
                  (type == .jpeg && ["jpg", "jpeg"].contains(ext)) || (type == .png && ext == "png") ||
                    ((type == .heic || type == .heif) && ["heic", "heif"].contains(ext)) else {
                throw Failure("照片格式与文件名不一致，或照片不完整。")
            }
        }
        try Task.checkCancellation()
        return Asset(entry: entry, url: url, scratch: scratch)
    }

    func list() throws -> [Asset] {
        let fm = FileManager.default
        guard fm.fileExists(atPath: root.path) else { return [] }
        var seen = Set<String>(), result = [Asset]()
        for group in try fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)
            .sorted(by: { $0.lastPathComponent < $1.lastPathComponent }) {
            let meta = try group.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
            guard UUID(uuidString: group.lastPathComponent) != nil, meta.isDirectory == true, meta.isSymbolicLink != true else {
                throw Failure("影像目录异常，已保留原件。")
            }
            let index = try Data(contentsOf: group.appendingPathComponent("index.json"))
            for entry in try JSONDecoder().decode([Entry].self, from: index) {
                guard entry.valid, seen.insert(entry.digest).inserted else { throw Failure("影像索引异常，已保留原件。") }
                let item = group.appendingPathComponent(entry.digest, isDirectory: true).appendingPathComponent(entry.name)
                result.append(Asset(entry: entry, url: item, scratch: nil))
            }
        }
        return result
    }

    // Scrolling the event list must not read and hash every video. Check the local
    // inventory and sizes here; preview and export still verify the complete bytes.
    func inventory() async throws -> Inventory {
        try Task.checkCancellation()
        let assets = try list()
        var videos = 0
        for asset in assets {
            try Task.checkCancellation()
            guard try Self.fileSize(asset.url) == asset.bytes else {
                throw Failure("本机原件大小已变化。")
            }
            if asset.video { videos += 1 }
        }
        return Inventory(photos: assets.count - videos, videos: videos)
    }

    func prepare(_ selected: [Asset], existing: [Asset]) async throws -> Batch {
        let previous = Set(existing.map(\.id))
        var seen = previous
        let scratch = try Scratch()
        var entries = [Entry]()
        for asset in selected {
            try Task.checkCancellation()
            guard asset.pending else { throw Failure("请选择待保存文件。") }
            guard seen.insert(asset.id).inserted else { continue }
            let folder = scratch.directory.appendingPathComponent(asset.id, isDirectory: true)
            try Self.makeDirectory(folder)
            let target = folder.appendingPathComponent(asset.name)
            let copy = try Self.digest(asset.url, copyingTo: target)
            guard copy.digest == asset.id && copy.size == asset.bytes else { throw Failure("待保存原件已变更。") }
            entries.append(copy)
        }
        guard !entries.isEmpty else { throw Failure("所选文件已归档。") }
        try Self.write(JSONEncoder().encode(entries), to: scratch.directory.appendingPathComponent("index.json"), options: .atomic)
        try Task.checkCancellation()
        return Batch(directory: scratch, destination: root, previous: previous)
    }

    /// No suspension between the caller's final record check and the atomic same-volume rename.
    @MainActor func publish(_ batch: Batch, project: String, incident: String) throws {
        guard projectID == project, incidentID == incident, batch.destination == root,
              Set(try list().map(\.id)) == batch.previous else {
            throw Failure("项目、事件或附件已更新，请重新打开并核对。")
        }
        try Task.checkCancellation()
        try Self.makeDirectory(root)
        let target = root.appendingPathComponent(UUID().uuidString, isDirectory: true)
        try FileManager.default.moveItem(at: batch.directory.directory, to: target)
    }
}
