import Foundation
import Combine

/// Owns an unsaved event and references to local originals for one editor lifetime.
@MainActor final class IncidentEditingSession: ObservableObject {
    typealias Asset = IncidentMediaLibrary.Asset
    typealias Failure = IncidentMediaLibrary.Failure
    @Published var draft: Incident
    @Published private(set) var pending: [Asset] = []
    @Published private(set) var archived: [Asset] = []
    @Published private(set) var notice = ""
    @Published private(set) var progress = ""
    private let initial: Incident
    private var saved: Incident?
    private let storage: URL?
    private var library: IncidentMediaLibrary?
    private var project = ""

    init(_ value: Incident, isNew: Bool, storage: URL? = nil) {
        draft = value
        initial = value
        saved = isNew ? nil : value
        self.storage = storage
    }

    var dirty: Bool { draft != (saved ?? initial) || !pending.isEmpty }
    var locksProject: Bool { !archived.isEmpty || !pending.isEmpty || !progress.isEmpty }
    var ready: Bool { library != nil && project == draft.projectId }

    func current(in store: OfflineStore) -> Bool {
        !store.loadFailed && store.incidents.first(where: { $0.id == draft.id }) == saved
    }

    private func check(_ store: OfflineStore) throws {
        guard current(in: store) else { throw Failure("事件已变更或无法读取，请关闭后重新核对。") }
        guard ready, store.projects.contains(where: { $0.id == draft.projectId }) else {
            throw Failure("请先选择本机可用的关联项目。")
        }
    }

    func load(_ store: OfflineStore) {
        guard !locksProject else { return }
        library = nil
        project = ""
        notice = ""
        guard current(in: store), !draft.projectId.isEmpty, store.projects.contains(where: { $0.id == draft.projectId }) else { return }
        do {
            let location = try IncidentMediaLibrary(projectID: draft.projectId, incidentID: draft.id, storage: storage)
            archived = try location.list()
            project = draft.projectId
            library = location
        } catch { notice = "本机影像未载入，原件已保留。\(error.localizedDescription)" }
    }

    func select(count: Int, store: OfflineStore, receive: (Int) async throws -> Asset) async throws {
        try check(store)
        var seen = Set((archived + pending).map(\.id))
        var prepared = [Asset]()
        defer { progress = "" }
        for i in 0..<count {
            try Task.checkCancellation()
            progress = "正在核对第 \(i + 1) 份，共 \(count) 份"
            let asset = try await receive(i)
            if asset.pending && seen.insert(asset.id).inserted { prepared.append(asset) }
        }
        try Task.checkCancellation()
        try check(store)
        pending.append(contentsOf: prepared)
        notice = prepared.count == count ? "" : "已跳过 \(count - prepared.count) 份重复文件。"
    }

    func discard(_ item: Asset) {
        guard item.pending, progress.isEmpty else { return }
        pending.removeAll { $0.id == item.id }
        notice = ""
    }

    func preview(_ item: Asset, in store: OfflineStore) async throws -> URL {
        try check(store)
        guard let local = (pending + archived).first(where: { $0.id == item.id && $0.pending == item.pending }) else {
            throw Failure("当前记录中没有该附件。")
        }
        progress = "正在核对原件…"
        defer { progress = "" }
        let url = try await local.checkedURL()
        try Task.checkCancellation()
        try check(store)
        return url
    }

    func save(in store: OfflineStore) async throws {
        if let error = draft.validationError { throw Failure(error) }
        guard current(in: store) else { throw Failure("事件已被更新，请重新打开，当前内容尚未提交。") }
        progress = "正在保存事件…"
        defer { progress = "" }
        var batch: IncidentMediaLibrary.Batch?
        if !pending.isEmpty {
            try check(store)
            progress = "正在核对并保存影像…"
            batch = try await library?.prepare(pending, existing: archived)
            try check(store)
        }
        try Task.checkCancellation()
        // Text changes use exactly the pre-existing queue. Media-only additions do not create a sync revision.
        if saved != draft {
            if let message = store.updateIncident(draft, expectedUpdatedAt: saved?.updatedAt) { throw Failure(message) }
            guard let record = store.incidents.first(where: { $0.id == draft.id }) else { throw Failure("找不到已保存事件。") }
            saved = record
            draft = record
        }
        if let batch, let library {
            do {
                try library.publish(batch, project: draft.projectId, incident: draft.id)
                pending.removeAll()
            } catch {
                throw Failure("事件文字已保存，影像尚未归档。请保留本页重试。\n\(error.localizedDescription)")
            }
        }
    }
}
