import CoreGraphics
import XCTest

final class MobileFlowTests: XCTestCase {
    override func setUpWithError() throws { continueAfterFailure = false }
    func testIncidentMediaFromPhotos() throws {
        #if targetEnvironment(simulator)
        let env = ProcessInfo.processInfo.environment
        guard let marker = env["DESKBOX_INCIDENT_QA"], !marker.isEmpty, marker == env["SIMULATOR_UDID"] else {
            throw XCTSkip("This test requires an isolated DeskBox simulator with synthetic photos.")
        }
        let app = XCUIApplication()
        app.launchArguments = ["--hologram-preview", "incidents", "-AppleLanguages", "(en)"]
        app.launch()
        func capture(_ name: String) {
            let image = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
            image.name = "incident-" + name
            image.lifetime = .keepAlways
            add(image)
        }
        func reach(_ key: String, scroll: Bool = true) -> XCUIElement {
            let control = app.buttons[key].firstMatch
            if scroll {
                let top = app.buttons["incident.save"].frame.maxY + 10
                let bottom = app.frame.maxY - 15
                for _ in 0..<7 {
                    let exists = control.exists
                    let frame = exists ? control.frame : .zero
                    if exists && frame.minY >= top && frame.maxY <= bottom && control.isHittable { break }
                    // A full flick on the SE jumps from above the picker row to
                    // below it. Drag less than one third of a screen, stopping
                    // before releasing the finger so scrolling has no momentum.
                    let export = app.buttons["incident.export"].firstMatch
                    let above = !frame.isEmpty ? frame.minY < top :
                        (key == "incident.files" && export.exists && export.isHittable)
                    let origin = app.coordinate(withNormalizedOffset: CGVector(dx: 0.12, dy: 0.56))
                    let end = app.coordinate(withNormalizedOffset: CGVector(dx: 0.12, dy: above ? 0.83 : 0.29))
                    origin.press(forDuration: 0.08, thenDragTo: end, withVelocity: .slow, thenHoldForDuration: 0.25)
                }
            }
            if !control.waitForExistence(timeout: 5) || !control.isHittable {
                capture("missing-" + key)
                print("Control not reachable: " + key + "\n" + app.debugDescription)
                XCTFail("Expected reachable control " + key)
            }
            return control
        }
        guard app.buttons["incident.record.qa-incident"].waitForExistence(timeout: 10) else {
            print(app.debugDescription)
            return XCTFail("Missing isolated incident")
        }
        let archivedRow = app.buttons.matching(NSPredicate(format: "identifier == %@ AND label CONTAINS %@",
                                                           "incident.record.qa-incident", "本机照片 1 · 视频 1")).firstMatch
        XCTAssertFalse(archivedRow.exists)
        capture("list")
        app.buttons["incident.record.qa-incident"].tap()
        XCTAssertTrue(app.descendants(matching: .any)["incident.project"].firstMatch.waitForExistence(timeout: 12))
        XCTAssertTrue(app.buttons["incident.save"].isHittable)
        capture("editing")
        let photos = reach("incident.photo-library")
        let files = reach("incident.files")
        XCTAssertGreaterThanOrEqual(photos.frame.width, 100, "The photo picker title must fit alongside its icon")
        XCTAssertGreaterThanOrEqual(files.frame.width, 100, "The file picker title must fit alongside its icon")
        XCTAssertFalse(photos.frame.intersects(files.frame))
        capture("actions")
        photos.tap()
        // A newly booted simulator can take longer than the app to load Photos.
        let loading = app.navigationBars["PUPickerUnavailableView"]
        if loading.waitForExistence(timeout: 4) {
            _ = loading.waitForNonExistence(timeout: 90)
        }
        capture("library")
        func pick(_ pattern: String, _ name: String) {
            // Photos also labels the entire grid with the concatenated asset names.
            // Select only a single visible thumbnail from this disposable library.
            let items = app.images.matching(NSPredicate(format: "label MATCHES[c] %@", pattern))
            let bounds = app.frame
            guard items.firstMatch.waitForExistence(timeout: 35),
                  let thumbnail = items.allElementsBoundByIndex.first(where: {
                      let rect = $0.frame
                      return rect.width > 0 && rect.width < bounds.width / 2 && bounds.contains(rect)
                  }) else {
                capture("picker")
                print("Picker tree\n" + app.debugDescription)
                XCTFail("Missing synthetic " + name)
                return
            }
            thumbnail.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).tap()
        }
        pick("(Photo|照片|图片|Screenshot|屏幕快照)([,， ].*)?", "photo")
        pick("(Video|视频)([,， ].*)?", "video")
        let addButton = app.buttons.matching(NSPredicate(format: "label MATCHES[c] %@", "(Add|添加|完成|Done|Confirm|确认)(.*)")).firstMatch
        guard addButton.waitForExistence(timeout: 10), addButton.isEnabled else {
            capture("selection")
            print(app.debugDescription)
            return XCTFail("Photos did not enable the confirmation for the selected assets")
        }
        addButton.tap()
        let pending = app.buttons["incident.discard"].firstMatch
        if !pending.waitForExistence(timeout: 35) {
            capture("after-picker")
            print(app.debugDescription)
        }
        XCTAssertTrue(pending.exists)
        _ = reach("incident.view-photo")
        _ = reach("incident.view-video")
        capture("pending")
        reach("incident.save", scroll: false).tap()
        guard archivedRow.waitForExistence(timeout: 12) else {
            capture("missing-counts")
            print(app.debugDescription)
            return XCTFail("The event list must show the archived photo and video after a media-only save")
        }
        capture("saved-list")
        app.terminate()
        app.launch()
        XCTAssertTrue(archivedRow.waitForExistence(timeout: 12))
        archivedRow.tap()
        let locked = app.descendants(matching: .any).matching(NSPredicate(
            format: "identifier == %@ AND label CONTAINS %@ AND label CONTAINS %@",
            "incident.project", "已锁定", "验证项目")).firstMatch
        guard locked.waitForExistence(timeout: 12) else {
            capture("missing-project")
            print(app.debugDescription)
            return XCTFail("A saved attachment must retain a readable locked project name")
        }
        capture("reopened")
        _ = reach("incident.export")
        _ = reach("incident.view-video")
        XCTAssertFalse(app.buttons["incident.discard"].firstMatch.exists)
        capture("archived")
        for kind in ["video", "photo"] {
            reach("incident.view-" + kind).tap()
            let done = app.buttons["incident.preview-back"]
            if !done.waitForExistence(timeout: 25) {
                capture(kind + "-viewer")
                print(app.debugDescription)
            }
            XCTAssertTrue(done.isHittable)
            if kind == "video" {
                let play = app.buttons["incident.video-toggle"]
                guard play.waitForExistence(timeout: 25) else {
                    capture("movie-load")
                    print(app.debugDescription)
                    return XCTFail("The local movie did not become playable")
                }
                play.tap()
                let elapsed = app.staticTexts.matching(NSPredicate(format: "identifier == %@ AND label MATCHES %@",
                                      "incident.video-clock", "00:0[1-6] / 00:06")).firstMatch
                guard elapsed.waitForExistence(timeout: 25) else {
                    capture("movie-clock")
                    print(app.debugDescription)
                    return XCTFail("The player did not advance on the six-second fixture")
                }
                print("PASS native movie playback " + elapsed.label)
                capture("video")
                // Pause and seek. Read the visible clock after the slider releases.
                if play.label.contains("暂停") { play.tap() }
                let position = app.sliders["incident.video-position"]
                XCTAssertTrue(position.waitForExistence(timeout: 10))
                position.adjust(toNormalizedSliderPosition: 0.50)
                let middle = app.staticTexts.matching(NSPredicate(format: "identifier == %@ AND label MATCHES %@",
                                      "incident.video-clock", "00:0[23] / 00:06")).firstMatch
                XCTAssertTrue(middle.waitForExistence(timeout: 10))
                capture("video-position")
            } else {
                // The header appears before an asynchronous image decoder has finished.
                let picture = app.images["incident.photo-content"]
                guard picture.waitForExistence(timeout: 25), picture.frame.height > 0 else {
                    capture("photo-load")
                    print(app.debugDescription)
                    return XCTFail("Expected the decoded local photo")
                }
                capture("photo")
                let height = picture.frame.height
                picture.doubleTap()
                XCTAssertGreaterThan(picture.frame.height, height)
                capture("photo-zoom")
            }
            done.tap()
            XCTAssertTrue(app.buttons["incident.save"].waitForExistence(timeout: 10))
            _ = reach("incident.export")
        }
        reach("incident.export").tap()
        // On a cold launch Files can show Locations, even during export. Only
        // the local provider on this disposable QA device is an allowed destination.
        let local = app.otherElements.matching(NSPredicate(format: "identifier CONTAINS %@",
                                               "Source: com.apple.FileProvider.LocalStorage")).firstMatch
        func enterDeviceStorage() {
            if local.waitForExistence(timeout: 5) { return }
            let onDevice = app.cells.matching(NSPredicate(
                format: "identifier == %@ OR label IN %@", "DOC.sidebar.item.On My iPhone",
                ["On My iPhone", "我的 iPhone"])).firstMatch
            if onDevice.waitForExistence(timeout: 15), onDevice.isHittable, !local.exists { onDevice.tap() }
        }
        enterDeviceStorage()
        let saveCopy = app.buttons.matching(NSPredicate(format: "label IN %@ AND identifier != %@",
                                          ["Save", "存储", "保存"], "incident.save")).firstMatch
        guard local.waitForExistence(timeout: 25), saveCopy.waitForExistence(timeout: 10) else {
            capture("export-picker")
            print(app.debugDescription)
            return XCTFail("The disposable local Files destination did not appear")
        }
        capture("export")
        saveCopy.tap()
        XCTAssertTrue(local.waitForNonExistence(timeout: 25))
        XCTAssertTrue(app.buttons["incident.save"].waitForExistence(timeout: 10))
        reach("incident.files").tap()
        // A new picker opens Recents on iOS 26. A just-written file need not
        // appear there. Browse explicitly to the same device-local provider.
        let browse = app.tabBars.buttons.matching(NSPredicate(format: "label IN %@", ["Browse", "浏览"])).firstMatch
        if browse.waitForExistence(timeout: 20), !local.exists { browse.tap() }
        enterDeviceStorage()
        let candidates = local.cells.matching(NSPredicate(
            format: "label CONTAINS[c] %@ OR label CONTAINS[c] %@", "engineering-factory", "incident-test"))
        guard local.waitForExistence(timeout: 15), candidates.firstMatch.waitForExistence(timeout: 15),
              let original = candidates.allElementsBoundByIndex.first(where: {
                  $0.isHittable && $0.frame.height < app.frame.height / 2
              }) else {
            capture("file-picker")
            print(app.debugDescription)
            return XCTFail("The exported file did not appear in Files")
        }
        capture("import")
        original.tap()
        // The Files sheet runs in another process. Its new navigation button can
        // appear before the local selection has settled. Check the selected cell
        // and the actual provider both before opening and before any retry.
        let selected = candidates.matching(NSPredicate(format: "selected == true")).firstMatch
        let open = local.navigationBars.buttons.matching(NSPredicate(format: "label IN %@",
                                       ["Open", "打开", "Import", "导入", "Add", "添加"])).firstMatch
        if selected.waitForExistence(timeout: 10), open.waitForExistence(timeout: 10) {
            capture("selected")
            for attempt in 1...2 {
                guard local.exists, selected.exists, open.isEnabled, open.isHittable else { break }
                print("Opening the selected local QA file, attempt \(attempt)")
                open.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).tap()
                if local.waitForNonExistence(timeout: 10) { break }
            }
        }
        let duplicate = app.staticTexts["已跳过 1 份重复文件。"]
        guard local.waitForNonExistence(timeout: 15) else {
            capture("open-picker")
            print(app.debugDescription)
            return XCTFail("The local Files picker did not finish opening the selected copy")
        }
        if !duplicate.waitForExistence(timeout: 5) || !duplicate.isHittable { app.swipeUp() }
        guard duplicate.waitForExistence(timeout: 15) else {
            capture("after-import")
            print(app.debugDescription)
            return XCTFail("Re-importing the exported original must match its existing content hash")
        }
        XCTAssertFalse(app.buttons["incident.discard"].firstMatch.exists)
        capture("duplicate")
        // With the accessibility font, search must have its own space. Scroll
        // to the end of the actual saved record and check its last line.
        app.terminate()
        app.launchArguments = ["--hologram-preview", "incidents-large", "-AppleLanguages", "(en)"]
        app.launch()
        let search = app.textFields["workspace.search"]
        let clear = app.buttons["workspace.search.clear"]
        guard archivedRow.waitForExistence(timeout: 15), search.waitForExistence(timeout: 10) else {
            capture("no-search")
            print(app.debugDescription)
            return XCTFail("The large-text event list must expose search and the saved record")
        }
        XCTAssertLessThanOrEqual(search.frame.maxY, archivedRow.frame.minY)
        capture("search-large")
        search.tap()
        search.typeText("no-match-890")
        XCTAssertTrue(archivedRow.waitForNonExistence(timeout: 10))
        XCTAssertTrue(clear.waitForExistence(timeout: 5))
        clear.tap()
        XCTAssertTrue(archivedRow.waitForExistence(timeout: 10))
        search.tap()
        search.typeText("pt-101\n")
        XCTAssertTrue(archivedRow.waitForExistence(timeout: 10))
        if archivedRow.frame.maxY > app.frame.maxY - 20 { app.swipeUp() }
        capture("search-match")
        XCTAssertTrue(archivedRow.isHittable)
        XCTAssertLessThanOrEqual(archivedRow.frame.maxY, app.frame.maxY)
        XCTAssertEqual(search.value as? String, "pt-101")
        clear.tap()
        XCTAssertTrue(archivedRow.waitForExistence(timeout: 10))
        print("PASS large-text lookup, clearing and archived event visibility")
        print("PASS native incident photo and video round trip")
        #else
        throw XCTSkip("Simulator-only test.")
        #endif
    }


    func testKeyboardAndHologramRoundTrip() {
        let app = XCUIApplication(); app.launchArguments = ["--hologram-preview", "ai-keyboard", "--qa-keyboard"]; app.launch()
        let field = app.descendants(matching: .any)["ai.composer"].firstMatch
        XCTAssertTrue(field.waitForExistence(timeout: 10))
        let tutorial = app.buttons["Continue"]
        if tutorial.waitForExistence(timeout: 2) { tutorial.tap() }
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        field.tap(); field.typeText("Check project tasks")
        XCTAssertTrue(field.isHittable)
        XCTAssertTrue(app.buttons["发送问题"].exists)
        XCTAssertLessThanOrEqual(field.frame.maxY, app.keyboards.firstMatch.frame.minY + 1)
        XCTAssertLessThanOrEqual(app.buttons["发送问题"].frame.maxY, app.keyboards.firstMatch.frame.minY + 1)
        let shot = XCTAttachment(screenshot: app.screenshot()); shot.name = "AI keyboard and send controls"; shot.lifetime = .keepAlways; add(shot)
        app.buttons["ai.hologram"].tap()
        XCTAssertTrue(app.buttons["退出全息通话"].waitForExistence(timeout: 5))
        app.buttons["退出全息通话"].tap()
        XCTAssertTrue(app.buttons["ai.hologram"].waitForExistence(timeout: 5))
    }
    func testHologramScreenAndExplicitInterruption() {
        let app = XCUIApplication()
        for initiallyAwake in [false, true] {
            app.launchArguments = ["--hologram-preview", "ai", "--qa-screen-state"] + (initiallyAwake ? ["--qa-idle-disabled"] : [])
            app.launch()
            let screen = app.staticTexts["qa.screen-state"]
            XCTAssertTrue(screen.waitForExistence(timeout: 10))
            XCTAssertEqual(screen.label, initiallyAwake ? "awake" : "automatic")
            app.buttons["ai.hologram"].tap()
            let close = app.buttons["退出全息通话"]
            XCTAssertTrue(close.waitForExistence(timeout: 5))
            XCTAssertTrue(close.waitForValue("awake"))
            let caption = app.staticTexts["模拟预览：已为你整理今天的任务。"]
            XCTAssertTrue(caption.waitForExistence(timeout: 5))
            for point in [CGVector(dx: 0.5, dy: 0.25), CGVector(dx: 0.4, dy: 0.45), CGVector(dx: 0.6, dy: 0.6)] {
                app.coordinate(withNormalizedOffset: point).tap()
            }
            XCTAssertTrue(caption.exists)
            XCTAssertTrue(close.waitForValue("awake"))
            app.buttons["打断后提问"].tap()
            XCTAssertTrue(app.staticTexts["我在听。"].waitForExistence(timeout: 5))
            XCTAssertTrue(close.waitForValue("awake"))
            XCUIDevice.shared.press(.home); app.activate()
            XCTAssertTrue(app.buttons["重新连接"].waitForExistence(timeout: 5))
            XCTAssertTrue(close.waitForValue(initiallyAwake ? "awake" : "automatic"))
            app.buttons["重新连接"].tap()
            XCTAssertTrue(caption.waitForExistence(timeout: 5))
            XCTAssertTrue(close.waitForValue("awake"))
            let shot = XCTAttachment(screenshot: app.screenshot()); shot.name = "Hologram awake, ordinary taps safe, explicit reconnect"; shot.lifetime = .keepAlways; add(shot)
            close.tap()
            XCTAssertTrue(screen.waitForExistence(timeout: 5))
            XCTAssertEqual(screen.label, initiallyAwake ? "awake" : "automatic")
            // A second entry and exit must not overwrite the original auto-lock setting.
            app.buttons["ai.hologram"].tap(); XCTAssertTrue(close.waitForExistence(timeout: 5)); XCTAssertTrue(close.waitForValue("awake")); close.tap()
            XCTAssertTrue(screen.waitForExistence(timeout: 5))
            XCTAssertEqual(screen.label, initiallyAwake ? "awake" : "automatic")
            app.terminate()
        }
    }
    func testToolCardsCollapseAndExpand() {
        let app = XCUIApplication(); app.launchArguments = ["--hologram-preview", "tool-history"]; app.launch()
        let card = app.buttons["ai.tool.toggle.deskbox_tasks"]
        let raw = app.descendants(matching: .any)["ai.tool.raw"].firstMatch
        XCTAssertTrue(card.waitForExistence(timeout: 10))
        XCTAssertTrue((card.value as? String)?.contains("已收起") == true)
        XCTAssertFalse(raw.exists)
        XCTAssertFalse(app.staticTexts.containing(NSPredicate(format: "label CONTAINS %@", "• 超滤SIP")).firstMatch.exists)
        let collapsed = XCTAttachment(screenshot: app.screenshot()); collapsed.name = "Tool result collapsed"; collapsed.lifetime = .keepAlways; add(collapsed)
        card.tap()
        XCTAssertTrue(app.staticTexts.containing(NSPredicate(format: "label CONTAINS %@", "• 超滤SIP")).firstMatch.waitForExistence(timeout: 5))
        XCTAssertFalse(raw.exists)
        let expanded = XCTAttachment(screenshot: app.screenshot()); expanded.name = "Readable tool result expanded"; expanded.lifetime = .keepAlways; add(expanded)
        app.buttons["ai.tool.raw-toggle.deskbox_tasks"].tap()
        XCTAssertTrue(raw.waitForExistence(timeout: 5))
        app.buttons["ai.tool.raw-toggle.deskbox_tasks"].tap()
        XCTAssertFalse(raw.exists)
        card.tap()
        XCTAssertTrue((card.value as? String)?.contains("已收起") == true)
        XCTAssertTrue(app.staticTexts.containing(NSPredicate(format: "label CONTAINS %@", "• 超滤SIP")).firstMatch.waitForNonExistence(timeout: 5))
    }
    func testAttachmentPreviewAndRemove() {
        let app = XCUIApplication(); app.launchArguments = ["--hologram-preview", "ai-attachment"]; app.launch()
        let preview = app.buttons["ai.attachment.preview.qa-attachment"]
        XCTAssertTrue(preview.waitForExistence(timeout: 10))
        XCTAssertTrue(app.buttons["ai.attach"].isHittable)
        preview.tap()
        XCTAssertTrue(app.descendants(matching: .any)["ai.attachment.text.qa-attachment"].waitForExistence(timeout: 5))
        preview.tap()
        XCTAssertTrue(app.descendants(matching: .any)["ai.attachment.text.qa-attachment"].waitForNonExistence(timeout: 5))
        let composer = app.descendants(matching: .any)["ai.composer"].firstMatch
        composer.tap()
        let tutorial = app.buttons["Continue"]
        if tutorial.waitForExistence(timeout: 2) { tutorial.tap() }
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5))
        composer.typeText("Review attachment")
        XCTAssertTrue(app.descendants(matching: .any)["ai.attachment.compact"].firstMatch.exists)
        XCTAssertLessThanOrEqual(app.buttons["发送问题"].frame.maxY, app.keyboards.firstMatch.frame.minY + 1)
        let screenshot = XCTAttachment(screenshot: app.screenshot()); screenshot.name = "Attachment preview and remove"; screenshot.lifetime = .keepAlways; add(screenshot)
        app.buttons["ai.attachment.remove"].tap()
        XCTAssertTrue(app.descendants(matching: .any)["ai.attachment.compact"].firstMatch.waitForNonExistence(timeout: 5))
        XCTAssertTrue(app.descendants(matching: .any)["ai.composer"].isHittable)
    }
    func testWorkspaceTabsAndTaskSave() {
        let app = XCUIApplication(); app.launchArguments = ["--hologram-preview", "workspace"]; app.launch()
        XCTAssertTrue(app.tabBars.buttons["任务"].waitForExistence(timeout: 10)); app.tabBars.buttons["任务"].tap()
        app.buttons["新建任务"].tap()
        let title = app.descendants(matching: .any)["task.title"].firstMatch
        XCTAssertTrue(title.waitForExistence(timeout: 5)); title.tap(); title.typeText("QA offline task")
        app.buttons["保存"].tap()
        XCTAssertTrue(app.staticTexts["QA offline task"].waitForExistence(timeout: 5))
        for name in ["项目", "事件", "AI", "首页"] { app.tabBars.buttons[name].tap(); XCTAssertTrue(app.tabBars.buttons[name].isSelected) }
    }
    func testAIEnvironmentPersistsWithoutComputer() {
        let app = XCUIApplication(); app.launchArguments = ["--hologram-preview", "ai-settings", "--qa-preserve-environment"]; app.launch()
        let picker = app.buttons["ai.environment"]
        XCTAssertTrue(picker.waitForExistence(timeout: 10)); picker.tap(); app.buttons["本地隔离"].tap()
        app.buttons["ai.settings.save"].tap()
        XCTAssertTrue(app.staticTexts["已保存 · 本地隔离"].waitForExistence(timeout: 5))
        XCTAssertFalse(app.textFields["文字模型"].exists)
        app.terminate(); app.launch()
        XCTAssertTrue(picker.waitForExistence(timeout: 10))
        XCTAssertFalse(app.textFields["文字模型"].exists)
        let local = XCTAttachment(screenshot: app.screenshot()); local.name = "Local environment survives reopening"; local.lifetime = .keepAlways; add(local)
        picker.tap(); app.buttons["网络开放"].tap(); app.buttons["ai.settings.save"].tap()
        XCTAssertTrue(app.textFields["文字模型"].waitForExistence(timeout: 5))
        app.terminate(); app.launch()
        XCTAssertTrue(app.textFields["文字模型"].waitForExistence(timeout: 10))
    }
}

private extension XCUIElement {
    func waitForValue(_ expected: String) -> Bool {
        let condition = XCTNSPredicateExpectation(predicate: NSPredicate(format: "value == %@", expected), object: self)
        return XCTWaiter.wait(for: [condition], timeout: 5) == .completed
    }
}
