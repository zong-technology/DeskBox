import Foundation

@main struct IncidentMediaCheck {
    @MainActor static func main() async throws {
        typealias Library = IncidentMediaLibrary
        typealias Session = IncidentEditingSession
        var passed = 0
        func check(_ condition: Bool, _ name: String) {
            precondition(condition, "FAIL " + name)
            passed += 1
            print("PASS " + name)
        }
        func rejected(_ name: String, _ action: () async throws -> Void) async {
            do { try await action() } catch { check(true, name); return }
            preconditionFailure("unexpected success: " + name)
        }

        let fm = FileManager.default
        let test = fm.temporaryDirectory.appendingPathComponent("deskbox-field-check-" + UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: test, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: test) }
        let database = test.appendingPathComponent("offline.json")
        let media = test.appendingPathComponent("device")
        let project = "工程A/../相同名字", other = "工程B"
        let store = OfflineStore(fileURL: database)
        store.projects = [MobileProject(id: project, name: "同名"), MobileProject(id: other, name: "同名")]
        let value = Incident(projectId: project, equipment: "合成测试", description: "隔离测试用现场事件", attachmentIds: ["legacy"])
        let session = Session(value, isNew: true, storage: media)
        session.load(store)
        let library = try Library(projectID: project, incidentID: value.id, storage: media)
        let alternate = try Library(projectID: other, incidentID: value.id, storage: media)
        let png = URL(fileURLWithPath: "assets/engineering-factory.png")
        let clip = URL(fileURLWithPath: "tools/fixtures/incident-test.mp4")
        let camera = URL(fileURLWithPath: "tools/fixtures/incident-camera.heic")
        let quicktime = URL(fileURLWithPath: "tools/fixtures/incident-quicktime.mov")
        let photo = test.appendingPathComponent("测试照片-" + String(repeating: "现场", count: 18) + ".PNG")
        try fm.copyItem(at: png, to: photo)
        let inbox = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString + "-Inbox", isDirectory: true)
        try fm.createDirectory(at: inbox, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: inbox) }
        let copy = inbox.appendingPathComponent("picker-copy.png")
        let link = inbox.appendingPathComponent("provider.png")
        try fm.copyItem(at: photo, to: copy)
        try fm.createSymbolicLink(at: link, withDestinationURL: photo)
        Library.removePickerCopies([copy, photo, link])
        check(!fm.fileExists(atPath: copy.path) && fm.fileExists(atPath: link.path) && fm.fileExists(atPath: photo.path),
              "import cleanup only removes temporary inbox copies")
        let bad = test.appendingPathComponent("invalid.mp4")
        try Data("not a video".utf8).write(to: bad)
        await rejected("empty project is blocked") { _ = try Library(projectID: "", incidentID: value.id, storage: media) }
        await rejected("wrong container rejected") { _ = try await Library.select(bad) }
        let alias = test.appendingPathComponent("wrong.jpg")
        try fm.copyItem(at: png, to: alias)
        await rejected("wrong photo extension rejected") { _ = try await Library.select(alias) }
        let huge = test.appendingPathComponent("large.mov")
        try Data().write(to: huge)
        let handle = try FileHandle(forWritingTo: huge)
        try handle.truncate(atOffset: UInt64(Library.maximumBytes + 1))
        try handle.close()
        await rejected("512 MiB limit checked before decoding") { _ = try await Library.select(huge) }

        let selection = [photo, clip, png]
        try await session.select(count: selection.count, store: store) { try await Library.select(selection[$0]) }
        check(session.pending.count == 2 && session.pending.filter(\.video).count == 1 && session.dirty,
              "mixed import deduplicates renamed photos")
        check(session.locksProject && store.incidents.isEmpty && store.pending.isEmpty, "no write before save")
        let empty = Library.Inventory(photos: 0, videos: 0)
        check(try await library.inventory() == empty, "pending photos do not count as local archives")
        let pending = session.pending[0]
        try fm.removeItem(at: photo)
        let original = try await session.preview(pending, in: store)
        check(try Data(contentsOf: original) == Data(contentsOf: png), "staged bytes survive source removal")
        let panorama = try await Library.photoPreview(original)
        check(panorama.width == 2172 && panorama.height == 724, "decoded PNG preview preserves the fixture aspect ratio")
        let cameraView = try await Library.photoPreview(camera)
        check(cameraView.width == 64 && cameraView.height == 64, "native HEIC photo preview")
        let unreadable = test.appendingPathComponent("unreadable.png")
        try Data("not a photo".utf8).write(to: unreadable)
        await rejected("unreadable photo reports a failure") { _ = try await Library.photoPreview(unreadable) }
        await rejected("movie excluded from photo viewer") { _ = try await Library.photoPreview(clip) }
        await rejected("selection containing bad file is atomic") {
            try await session.select(count: 2, store: store) { try await Library.select($0 == 0 ? camera : bad) }
        }
        check(session.pending.count == 2, "existing selection preserved")
        let cancelled = Task { @MainActor in
            try await session.select(count: 1, store: store) { _ in try await Library.select(camera) }
        }
        cancelled.cancel()
        await rejected("cancellation stops selection") { try await cancelled.value }
        check(session.pending.count == 2 && session.progress.isEmpty, "cancel leaves no extra files in the editor")
        session.discard(pending)
        check(session.pending.count == 1 && fm.fileExists(atPath: png.path), "discard does not remove source")
        try await session.select(count: 1, store: store) { _ in pending }

        // A file currently blocks creation of the test vault. Retry the same save after correcting the path.
        try Data("blocked test directory".utf8).write(to: media)
        await rejected("archive failure after storing text is surfaced") { try await session.save(in: store) }
        check(store.incidents.count == 1 && store.pending.count == 1 && session.pending.count == 2, "partial result keeps pending originals")
        let unchanged = try Data(contentsOf: database)
        try fm.removeItem(at: media)
        try await session.save(in: store)
        check(!session.dirty && store.incidents.count == 1, "retry succeeds without duplicate event")
        check(try Data(contentsOf: database) == unchanged, "retry does not revise synchronized text")
        check(store.incidents[0].attachmentIds == ["legacy"] && !store.pending[0].json.contains(pending.name),
              "existing protocol IDs preserved, no local filename sent")
        check(try alternate.list().isEmpty, "same event ID in another project has no files")
        check(try await alternate.inventory() == empty, "same-name projects never share media counts")
        let second = try Library(projectID: project, incidentID: UUID().uuidString, storage: media)
        check(try second.list().isEmpty, "same project, different event is isolated")

        let reopened = OfflineStore(fileURL: database)
        let editor = Session(reopened.incidents[0], isNew: false, storage: media)
        editor.load(reopened)
        check(editor.archived.count == 2 && editor.locksProject && !editor.dirty, "reopen restores only linked originals")
        let firstBatch = Library.Inventory(photos: 1, videos: 1)
        check(try await library.inventory() == firstBatch, "counts survive relaunch without consulting legacy attachment IDs")
        for asset in editor.archived {
            let url = try await editor.preview(asset, in: reopened)
            check(try Data(contentsOf: url) == Data(contentsOf: asset.video ? clip : png), "verified preview and export use original bytes")
        }
        let extra = [camera, quicktime, png]
        try await editor.select(count: extra.count, store: reopened) { try await Library.select(extra[$0]) }
        check(editor.pending.count == 2, "HEIC and MOV import with an existing duplicate")
        check(try await library.inventory() == firstBatch, "an unsaved second batch leaves the list counts unchanged")
        let collision = try await library.prepare(editor.pending, existing: editor.archived)
        await rejected("publication cannot cross a project") {
            try library.publish(collision, project: other, incident: value.id)
        }
        try await editor.save(in: reopened)
        check(try Data(contentsOf: database) == unchanged, "media-only append leaves offline JSON unchanged")
        let records = try library.list()
        check(records.count == 4 && Set(records.map(\.id)).count == 4, "second batch linked without duplicates")
        check(try await library.inventory() == Library.Inventory(photos: 2, videos: 2), "media-only saves refresh both counts")
        let offscreen = Task { @MainActor in try await library.inventory() }
        offscreen.cancel()
        await rejected("leaving the row cancels its inventory read") { _ = try await offscreen.value }
        await rejected("stale batch cannot overwrite a newer index") {
            try library.publish(collision, project: project, incident: value.id)
        }
        let stale = Session(reopened.incidents[0], isNew: false, storage: media)
        stale.load(reopened)
        var changed = reopened.incidents[0]
        changed.owner = "另一次编辑"
        check(reopened.updateIncident(changed, expectedUpdatedAt: changed.updatedAt) == nil, "concurrent edit committed")
        await rejected("stale session cannot preview after a revision change") { _ = try await stale.preview(records[0], in: reopened) }
        await rejected("stale session cannot overwrite a newer record") { try await stale.save(in: reopened) }
        let broken = try await records[0].checkedURL()
        var content = try Data(contentsOf: broken)
        content[0] ^= 1
        try content.write(to: broken)
        await rejected("a same-size modification cannot pass the full content check") { _ = try await records[0].checkedURL() }
        try Data("changed".utf8).write(to: broken)
        await rejected("tampered original fails verification") { _ = try await records[0].checkedURL() }
        await rejected("the list flags a changed file size") { _ = try await library.inventory() }
        try fm.removeItem(at: broken)
        await rejected("the list flags missing originals") { _ = try await library.inventory() }
        print("PASS \(passed) native incident media checks")
    }
}
