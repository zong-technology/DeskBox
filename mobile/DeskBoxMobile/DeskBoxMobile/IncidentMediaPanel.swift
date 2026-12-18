import SwiftUI
import PhotosUI
import CoreTransferable
import UniformTypeIdentifiers
import QuickLook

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

// Keep Quick Look inside the editor's navigation stack. Presenting it from a
// recycled Form section can dismiss the enclosing editor sheet on iOS.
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
            } else if QLPreviewController.canPreview(url as NSURL) {
                OriginalPreview(url: url).frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ContentUnavailableView("本机无法预览此格式", systemImage: "photo.badge.exclamationmark",
                                       description: Text("返回事件。已归档的文件可导出原件查看。"))
            }
        }
        .toolbar(.hidden, for: .navigationBar)
        .background(MobileStyle.background).tint(MobileStyle.fieldAccent)
    }

    private struct OriginalPreview: UIViewControllerRepresentable {
        let url: URL
        final class Source: NSObject, QLPreviewControllerDataSource {
            let item: NSURL
            init(_ url: URL) { item = url as NSURL }
            func numberOfPreviewItems(in controller: QLPreviewController) -> Int { 1 }
            func previewController(_ controller: QLPreviewController, previewItemAt index: Int) -> QLPreviewItem { item }
        }
        func makeCoordinator() -> Source { Source(url) }
        func makeUIViewController(context: Context) -> QLPreviewController {
            let controller = QLPreviewController()
            controller.dataSource = context.coordinator
            return controller
        }
        func updateUIViewController(_ controller: QLPreviewController, context: Context) {}
    }
}

struct IncidentOriginalExport: UIViewControllerRepresentable, Identifiable {
    let id = UUID()
    let url: URL
    func makeUIViewController(context: Context) -> UIDocumentPickerViewController {
        UIDocumentPickerViewController(forExporting: [url], asCopy: true)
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
    @Binding var export: IncidentOriginalExport?
    @State private var picks = [PhotosPickerItem]()
    @State private var chooseFiles = false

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
        .fileImporter(isPresented: $chooseFiles, allowedContentTypes: [.jpeg, .png, .heic, .heif, .mpeg4Movie, .quickTimeMovie, .movie],
                      allowsMultipleSelection: true) { result in
            perform {
                let urls = try result.get()
                try await session.select(count: urls.count, store: store) { index in
                    let url = urls[index]
                    let scoped = url.startAccessingSecurityScopedResource()
                    defer { if scoped { url.stopAccessingSecurityScopedResource() } }
                    return try await IncidentMediaLibrary.select(url)
                }
            }
        }
    }

    @ViewBuilder private var importButtons: some View {
        PhotosPicker(selection: $picks, selectionBehavior: .ordered, matching: .any(of: [.images, .videos]),
                     preferredItemEncoding: .current) {
            importLabel("从相册选择", icon: "photo.on.rectangle.angled")
        }.accessibilityIdentifier("incident.photo-library")
        Button { chooseFiles = true } label: {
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
                perform { export = IncidentOriginalExport(url: try await session.preview(asset, in: store)) }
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
