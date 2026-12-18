import SwiftUI

/// The navigation bar stays available during decode, failure and zoom.
struct IncidentPhotoView: View {
    let url: URL
    @State private var photo: CGImage?
    @State private var error = ""

    var body: some View {
        Group {
            if let photo {
                ZoomPicture(photo: photo).id(url)
            } else if error.isEmpty {
                ProgressView("正在读取照片…")
            } else {
                ContentUnavailableView("本机无法显示照片", systemImage: "photo.badge.exclamationmark",
                    description: Text(error + " 已归档的文件可返回事件导出。"))
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .task(id: url) {
            photo = nil
            error = ""
            do { photo = try await IncidentMediaLibrary.photoPreview(url) }
            catch is CancellationError {}
            catch { self.error = error.localizedDescription }
        }
    }

    private struct ZoomPicture: UIViewRepresentable {
        let photo: CGImage

        func makeUIView(context: Context) -> Canvas {
            let view = Canvas()
            view.display(UIImage(cgImage: photo))
            return view
        }

        func updateUIView(_ view: Canvas, context: Context) {}

        final class Canvas: UIScrollView, UIScrollViewDelegate {
            private let picture = UIImageView()
            private var viewport = CGSize.zero

            func display(_ image: UIImage) {
                backgroundColor = .black
                contentInsetAdjustmentBehavior = .never
                maximumZoomScale = 6
                delegate = self
                picture.image = image
                picture.isAccessibilityElement = true
                picture.accessibilityTraits = .image
                picture.accessibilityIdentifier = "incident.photo-content"
                picture.accessibilityLabel = "现场照片"
                picture.accessibilityCustomActions = [
                    UIAccessibilityCustomAction(name: "放大或还原照片") { [weak self] _ in
                        guard let self else { return false }
                        self.toggle(at: CGPoint(x: self.picture.bounds.midX, y: self.picture.bounds.midY))
                        return true
                    }
                ]
                addSubview(picture)
                let tap = UITapGestureRecognizer(target: self, action: #selector(doubleTap(_:)))
                tap.numberOfTapsRequired = 2
                addGestureRecognizer(tap)
            }

            override func layoutSubviews() {
                super.layoutSubviews()
                guard bounds.size != viewport, bounds.width > 0, bounds.height > 0,
                      let image = picture.image else { return }
                viewport = bounds.size
                zoomScale = 1
                let fit = min(viewport.width / image.size.width, viewport.height / image.size.height)
                let size = CGSize(width: image.size.width * fit, height: image.size.height * fit)
                picture.frame = CGRect(origin: .zero, size: size)
                contentSize = size
                centerPicture()
                contentOffset = CGPoint(x: -contentInset.left, y: -contentInset.top)
            }

            func viewForZooming(in scrollView: UIScrollView) -> UIView? { picture }
            func scrollViewDidZoom(_ scrollView: UIScrollView) { centerPicture() }

            private func centerPicture() {
                let x = max(0, (bounds.width - picture.frame.width) / 2)
                let y = max(0, (bounds.height - picture.frame.height) / 2)
                contentInset = UIEdgeInsets(top: y, left: x, bottom: y, right: x)
                picture.accessibilityValue = "\(Int((zoomScale * 100).rounded()))%"
            }

            @objc private func doubleTap(_ gesture: UITapGestureRecognizer) {
                toggle(at: gesture.location(in: picture))
            }

            private func toggle(at location: CGPoint) {
                let animated = !UIAccessibility.isReduceMotionEnabled
                if zoomScale > 1 {
                    setZoomScale(1, animated: animated)
                } else {
                    let w = bounds.width / 2, h = bounds.height / 2
                    zoom(to: CGRect(x: location.x - w / 2, y: location.y - h / 2, width: w, height: h),
                         animated: animated)
                }
            }
        }
    }
}
