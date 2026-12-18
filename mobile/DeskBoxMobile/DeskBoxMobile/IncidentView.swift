import SwiftUI

struct IncidentView: View {
    @EnvironmentObject var store: OfflineStore
    @State private var query = ""
    @State private var state = "all"
    @State private var editing: Incident?
    @State private var mediaRevision = 0
    private var visible: [Incident] {
        store.incidents.filter { item in
            (state == "all" || item.status == state) && (query.isEmpty || [item.description, item.equipment, item.owner, item.cause, item.solution, projectName(item.projectId)].joined(separator: " ").localizedCaseInsensitiveContains(query))
        }.sorted { $0.updatedAt > $1.updatedAt }
    }
    private func projectName(_ id: String) -> String { store.projects.first { $0.id == id }?.name ?? (id.isEmpty ? "未关联项目" : id) }
    var body: some View {
        NavigationStack {
            List {
                Section {
                    VStack(alignment: .leading, spacing: 10) {
                        Picker("处理状态", selection: $state) {
                            Text("全部状态").tag("all")
                            ForEach(Incident.states, id: \.self) { value in Text(Incident(status: value).stateLabel).tag(value) }
                        }
                        Text("\(store.incidents.count) 项现场事件 · \(store.pending.filter { $0.entityType == "incident" }.count) 项文字待同步")
                            .font(.callout).foregroundStyle(MobileStyle.fieldInk)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    .padding(.vertical, 6)
                }.listRowBackground(FieldMountain())
                Section("调查与处理记录") {
                    if visible.isEmpty { ContentUnavailableView("暂无匹配事件", systemImage: "checkmark.shield", description: Text("记录现场现象、设备位号、根因和措施，并与电脑同步。")) }
                    ForEach(visible) { item in
                        let project = store.loadFailed || item.projectId.isEmpty ? nil : store.projects.first { $0.id == item.projectId }
                        Button { editing = item } label: {
                            IncidentRowLabel(item: item, project: project, mediaRevision: mediaRevision)
                                .id(project?.id)
                        }.buttonStyle(.plain).listRowBackground(MobileStyle.fieldSurface)
                            .accessibilityIdentifier("incident.record." + item.id)
                    }
                }
            }.workspacePage().tint(MobileStyle.fieldAccent).scrollDismissesKeyboard(.interactively).navigationTitle("现场事件")
            .workspaceSearch($query, title: "搜索事件", prompt: "搜索项目、设备、现象或负责人")
            .toolbar { ToolbarItem(placement: .topBarTrailing) { Button { editing = Incident() } label: { Label("新建事件", systemImage: "plus") } } }
            // A media-only save leaves the synchronized event revision untouched.
            .sheet(item: $editing, onDismiss: { mediaRevision += 1 }) { item in
                IncidentEditor(incident: item, isNew: !store.incidents.contains(where: { $0.id == item.id }))
            }
        }
    }
}

private struct IncidentRowLabel: View {
    let item: Incident
    let project: MobileProject?
    let mediaRevision: Int
    @State private var mediaNote: String?

    var body: some View {
        let name = project?.name ?? (item.projectId.isEmpty ? "未关联项目" : item.projectId)
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Label(item.severity, systemImage: "exclamationmark.triangle.fill")
                    .foregroundStyle(item.severity == "S1" ? .red : .orange)
                Spacer()
                Text(item.stateLabel).foregroundStyle(.cyan)
            }.font(.caption.bold())
            Text(item.description).foregroundStyle(.primary)
            Text(name + (item.equipment.isEmpty ? "" : " · " + item.equipment))
            Text((item.owner.isEmpty ? "未指定负责人" : item.owner) + "  ·  " +
                 Date(timeIntervalSince1970: Double(item.updatedAt) / 1000).formatted(date: .numeric, time: .omitted))
            if let mediaNote {
                Label(mediaNote, systemImage: "photo.stack").font(.subheadline.weight(.medium))
                    .foregroundStyle(MobileStyle.fieldAccent)
            }
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.vertical, 6)
        .font(.subheadline).foregroundStyle(MobileStyle.fieldInk)
        .task(id: mediaRevision) {
            guard let project else { return }
            do {
                let library = try IncidentMediaLibrary(projectID: project.id, incidentID: item.id)
                let counts = try await library.inventory()
                try Task.checkCancellation()
                mediaNote = counts.photos + counts.videos > 0 ? "本机照片 \(counts.photos) · 视频 \(counts.videos)" : nil
            } catch {
                if !Task.isCancelled { mediaNote = "本机影像待核对" }
            }
        }
    }
}

@MainActor struct IncidentEditor: View {
    @EnvironmentObject private var store: OfflineStore
    @Environment(\.dismiss) private var dismiss
    @StateObject private var session: IncidentEditingSession
    @State private var error = ""
    @State private var confirmDiscard = false
    @State private var work: Task<Void, Never>?
    @State private var preview: URL?
    @State private var documents: IncidentDocumentPicker?

    init(incident: Incident, isNew: Bool = false) {
        _session = StateObject(wrappedValue: IncidentEditingSession(incident, isNew: isNew))
    }

    private var projectSelector: some View {
        let id = session.draft.projectId
        let project = store.projects.first { $0.id == id }
        let label = HStack {
            VStack(alignment: .leading, spacing: 5) {
                Text(session.locksProject ? "关联项目 · 已锁定" : "关联项目")
                    .font(.caption).foregroundStyle(MobileStyle.fieldInk)
                Text(project?.name ?? (id.isEmpty ? "未关联项目" : "原项目（待同步）"))
                    .lineLimit(nil).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 6)
            Image(systemName: session.locksProject ? "lock" : "chevron.up.chevron.down")
                .accessibilityHidden(true)
        }
        .multilineTextAlignment(.leading).frame(minHeight: 44)
        return Group {
            if session.locksProject {
                // Keep the project readable while attachments freeze the association.
                label.foregroundStyle(.primary).accessibilityElement(children: .combine)
            } else {
                Menu {
                    Picker("关联项目", selection: $session.draft.projectId) {
                        Text("未关联项目").tag("")
                        if !id.isEmpty && project == nil { Text("原项目（待同步）").tag(id) }
                        ForEach(store.projects) { Text($0.name).tag($0.id) }
                    }.pickerStyle(.inline)
                } label: { label }
            }
        }
        .accessibilityIdentifier("incident.project")
        .listRowBackground(FieldMountain())
    }

    var body: some View {
        NavigationStack {
            Form {
                Section("工程上下文") {
                    projectSelector
                    TextField("设备名称 / 位号，例如 PT-101", text: $session.draft.equipment, axis: .vertical)
                    TextField("负责人", text: $session.draft.owner, axis: .vertical)
                    DatePicker("发生时间", selection: Binding(
                        get: { Date(timeIntervalSince1970: Double(session.draft.occurredAt) / 1000) },
                        set: { session.draft.occurredAt = Int64($0.timeIntervalSince1970 * 1000) }))
                }
                Section("现场调查") {
                    TextField("现象描述", text: $session.draft.description, axis: .vertical).lineLimit(3...10)
                    Picker("严重程度", selection: $session.draft.severity) {
                        ForEach(["S1", "S2", "S3", "S4"], id: \.self) { Text($0) }
                    }
                    Picker("处理状态", selection: $session.draft.status) {
                        ForEach(Incident.states, id: \.self) { value in Text(Incident(status: value).stateLabel).tag(value) }
                    }
                }
                if session.current(in: store) {
                    IncidentMediaPanel(session: session, work: $work, error: $error, preview: $preview, documents: $documents)
                } else {
                    Text("这条记录已更新或无法读取。请保留所需文字后重新打开。").foregroundStyle(.orange)
                }
                Section("调查与处理") {
                    TextField("调查结果 / 根因", text: $session.draft.cause, axis: .vertical).lineLimit(3...8)
                    TextField("处理措施（解决或关闭前必填）", text: $session.draft.solution, axis: .vertical).lineLimit(3...8)
                }
                Section {
                    Text("事件文字按当前设置同步。收到另一端更新时会阻止覆盖，影像不会随文字上传。")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
            .disabled(work != nil)
            .workspacePage().tint(MobileStyle.fieldAccent).scrollDismissesKeyboard(.interactively)
            .navigationTitle("事件详情")
            .toolbarBackground(MobileStyle.fieldSurface, for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
            .navigationDestination(item: $preview) { url in
                IncidentOriginalView(url: url)
            }
            .safeAreaInset(edge: .bottom) {
                if !session.progress.isEmpty {
                    HStack { ProgressView(); Text(session.progress).fixedSize(horizontal: false, vertical: true) }
                        .font(.callout).padding().frame(maxWidth: .infinity).background(.regularMaterial)
                }
            }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(work == nil ? "取消" : "取消操作") {
                        if let work { work.cancel() }
                        else if session.dirty { confirmDiscard = true }
                        else { dismiss() }
                    }.accessibilityIdentifier("incident.cancel")
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("保存") { save() }
                        .disabled(work != nil || !session.current(in: store)).accessibilityIdentifier("incident.save")
                }
            }
            .onAppear { session.load(store) }
            .onChange(of: session.draft.projectId) { _, _ in session.load(store) }
            .onChange(of: store.projects.map(\.id)) { _, _ in session.load(store) }
            .interactiveDismissDisabled(session.dirty || work != nil)
            .confirmationDialog("放弃未保存的修改和待存影像？", isPresented: $confirmDiscard, titleVisibility: .visible) {
                Button("放弃修改", role: .destructive) { dismiss() }
                Button("继续编辑", role: .cancel) {}
            }
            .alert("现场事件", isPresented: Binding(get: { !error.isEmpty }, set: { if !$0 { error = "" } })) {
                Button("知道了") { error = "" }
            } message: { Text(error) }
        }
        .sheet(item: $documents) { picker in picker }
        .onChange(of: session.current(in: store) && store.projects.contains { $0.id == session.draft.projectId }) { _, available in
            if !available { preview = nil; documents = nil }
        }
    }

    private func save() {
        guard work == nil else { return }
        work = Task { @MainActor in
            defer { work = nil }
            do {
                try await session.save(in: store)
                dismiss()
            } catch is CancellationError {}
            catch { self.error = error.localizedDescription }
        }
    }
}
