import SwiftUI
import PhotosUI
import CoreTransferable
import UniformTypeIdentifiers

private struct FieldImport: Transferable {
    let asset: IncidentMediaLibrary.Asset

    // The system owns a picked URL only for the lifetime of this closure.
    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(importedContentType: .image) { received in
            FieldImport(asset: try await IncidentMediaLibrary.select(received.file))
        }
        FileRepresentation(importedContentType: .movie) { received in
            FieldImport(asset: try await IncidentMediaLibrary.select(received.file))
        }
    }
}

// Keep both viewers inside the editor's navigation stack so returning preserves the draft.
struct IncidentOriginalView: View {
    @Environment(\.dismiss) private var back
    let url: URL

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Button { back() } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "chevron.backward")
                        Text("返回事件")
                    }.frame(minHeight: 44)
                }
                .accessibilityIdentifier("incident.preview-back")
                Spacer()
                Text("现场影像").font(.headline)
            }
            .padding(.horizontal)
            .background(MobileStyle.fieldSurface)
            if IncidentMediaLibrary.isVideo(url) {
                IncidentVideoView(url: url)
            } else {
                IncidentPhotoView(url: url)
            }
        }
        .toolbar(.hidden, for: .navigationBar)
        .background(MobileStyle.background).tint(MobileStyle.fieldAccent)
    }
}

/// The editor owns this sheet across Form row reuse and navigation changes.
/// Import a system copy, never request write access to the provider's original.
struct IncidentDocumentPicker: UIViewControllerRepresentable, Identifiable {
    enum Request {
        case select(@MainActor ([URL]) -> Void)
        case export(URL)
    }
    let id = UUID()
    let request: Request

    @MainActor final class Coordinator: NSObject, UIDocumentPickerDelegate {
        let request: Request
        let dismiss: DismissAction
        init(_ request: Request, dismiss: DismissAction) {
            self.request = request
            self.dismiss = dismiss
        }
        func documentPickerWasCancelled(_ controller: UIDocumentPickerViewController) { dismiss() }
        func documentPicker(_ controller: UIDocumentPickerViewController, didPickDocumentsAt urls: [URL]) {
            dismiss()
            if case .select(let receive) = request, !urls.isEmpty { receive(urls) }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator(request, dismiss: contextDismiss) }
    @Environment(\.dismiss) private var contextDismiss

    func makeUIViewController(context: Context) -> UIDocumentPickerViewController {
        let picker: UIDocumentPickerViewController
        switch request {
        case .select:
            picker = UIDocumentPickerViewController(forOpeningContentTypes: [
                .jpeg, .png, .heic, .heif, .mpeg4Movie, .quickTimeMovie, .movie
            ], asCopy: true)
            picker.allowsMultipleSelection = true
        case .export(let url):
            picker = UIDocumentPickerViewController(forExporting: [url], asCopy: true)
        }
        picker.delegate = context.coordinator
        return picker
    }
    func updateUIViewController(_ controller: UIDocumentPickerViewController, context: Context) {}
}

struct FieldMountain: View {
    var body: some View {
        GeometryReader { size in
            Image(decorative: "FieldWorkspace").resizable().scaledToFill()
                .frame(width: size.size.width, height: size.size.height).clipped()
                .overlay(LinearGradient(colors: [MobileStyle.fieldSurface.opacity(0.96), MobileStyle.fieldSurface.opacity(0.60)],
                                        startPoint: .leading, endPoint: .trailing))
        }.accessibilityHidden(true)
    }
}

@MainActor struct IncidentMediaPanel: View {
    @EnvironmentObject private var store: OfflineStore
    @ObservedObject var session: IncidentEditingSession
    @Binding var work: Task<Void, Never>?
    @Binding var error: String
    @Binding var preview: URL?
    @Binding var documents: IncidentDocumentPicker?
    @State private var picks = [PhotosPickerItem]()

    var body: some View {
        Section {
            if session.ready && session.current(in: store) {
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 20) { importButtons }.fixedSize(horizontal: true, vertical: false)
                    VStack(alignment: .leading, spacing: 6) { importButtons }
                }
                .buttonStyle(.borderless)
                .tint(MobileStyle.fieldAccent)
                .listRowBackground(MobileStyle.fieldSurface)
                ForEach(session.pending + session.archived) { asset in mediaRow(asset) }
            } else if session.notice.isEmpty {
                Text("选择本机已有的项目后，可从相册或文件添加原件。")
                    .foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            }
            if !session.notice.isEmpty {
                Text(session.notice).font(.callout).fixedSize(horizontal: false, vertical: true)
            }
        } header: {
            Text("照片与视频  ·  \(session.archived.count) 已归档  /  \(session.pending.count) 待保存")
                .fixedSize(horizontal: false, vertical: true)
        } footer: {
            Text("影像只保存在这台 iPhone，每份最多 512 MiB。保留照片定位等原始信息。需要传到电脑时，保存后选择「导出原件」。")
                .fixedSize(horizontal: false, vertical: true)
        }
        .onChange(of: picks) { _, items in
            guard !items.isEmpty else { return }
            picks = []
            perform {
                try await session.select(count: items.count, store: store) { index in
                    guard let value = try await items[index].loadTransferable(type: FieldImport.self) else {
                        throw IncidentMediaLibrary.Failure("系统未能提供所选原件，请检查文件是否可用。")
                    }
                    return value.asset
                }
            }
        }
    }

    @ViewBuilder private var importButtons: some View {
        PhotosPicker(selection: $picks, selectionBehavior: .ordered, matching: .any(of: [.images, .videos]),
                     preferredItemEncoding: .current) {
            importLabel("从相册选择", icon: "photo.on.rectangle.angled")
        }.accessibilityIdentifier("incident.photo-library")
        Button {
            documents = IncidentDocumentPicker(request: .select { urls in
                perform {
                    defer { IncidentMediaLibrary.removePickerCopies(urls) }
                    try await session.select(count: urls.count, store: store) { index in
                        try await IncidentMediaLibrary.select(urls[index])
                    }
                }
            })
        } label: {
            importLabel("从文件添加", icon: "folder.badge.plus")
        }.accessibilityIdentifier("incident.files")
    }

    // A Form can collapse a system Label to its icon. Keep the visible title in
    // the button layout, including the vertical fallback for larger text.
    private func importLabel(_ title: String, icon: String) -> some View {
        HStack(spacing: 8) {
            Image(systemName: icon).accessibilityHidden(true)
            Text(title).fixedSize(horizontal: false, vertical: true)
        }.frame(minHeight: 44).contentShape(Rectangle())
    }

    private func mediaRow(_ asset: IncidentMediaLibrary.Asset) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Label {
                Text(asset.name).font(.body.weight(.medium)).fixedSize(horizontal: false, vertical: true)
            } icon: {
                Image(systemName: asset.video ? "film" : "photo").foregroundStyle(MobileStyle.fieldAccent)
            }
            Text("\(asset.pending ? "待保存" : "本机已归档") · \(asset.video ? "视频" : "照片") · \(ByteCountFormatter.string(fromByteCount: asset.bytes, countStyle: .file))")
                .font(.subheadline).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 26) { rowActions(asset) }.fixedSize(horizontal: true, vertical: false)
                VStack(alignment: .leading) { rowActions(asset) }
            }.buttonStyle(.borderless)
        }.listRowBackground(MobileStyle.fieldSurface)
    }

    @ViewBuilder private func rowActions(_ asset: IncidentMediaLibrary.Asset) -> some View {
        Button {
            perform { preview = try await session.preview(asset, in: store) }
        } label: {
            mediaAction(asset.video ? "查看视频" : "查看照片")
        }
        .accessibilityIdentifier(asset.video ? "incident.view-video" : "incident.view-photo")
        if asset.pending {
            Button { session.discard(asset) } label: { mediaAction("移除待存") }
                .accessibilityIdentifier("incident.discard")
        } else {
            Button {
                perform { documents = IncidentDocumentPicker(request: .export(try await session.preview(asset, in: store))) }
            } label: {
                mediaAction("导出原件")
            }
            .accessibilityIdentifier("incident.export")
        }
    }

    private func mediaAction(_ title: String) -> some View {
        Text(title).fixedSize(horizontal: false, vertical: true)
            .frame(minWidth: 44, minHeight: 44).contentShape(Rectangle())
    }

    private func perform(_ operation: @escaping () async throws -> Void) {
        guard work == nil else { return }
        work = Task { @MainActor in
            defer { work = nil }
            do { try await operation() }
            catch is CancellationError {}
            catch { if !Task.isCancelled { self.error = error.localizedDescription } }
        }
    }
}
