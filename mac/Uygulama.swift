// Menü çubuğu simgesi ve pencerelerin birbirine bağlanması.
import AppKit
import Combine
import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem!
    private let popover = NSPopover()
    private var hosting: NSHostingController<PanelView>!
    private var store: Store!
    private var keyTap: KeyTap!
    private var lcd: Lcd!
    private var card: WeekCard!
    private var watcher: AnyCancellable?
    private var summaryReady = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        let stats = Stats()
        // Store açılırken sayaca bakar ve haftayı kapatabilir; bu yüzden önce bağla.
        stats.onWeekEnded = { [weak self] in self?.announceSummary() }
        store = Store(player: Player(sample: loadSample()), stats: stats)
        lcd = Lcd(store: store)
        card = WeekCard(store: store)
        store.lcdChanged = { [weak self] visible in self?.lcd.setVisible(visible) }
        store.styleChanged = { [weak self] in self?.lcd.restyle() }
        store.showWeek = { [weak self] in self?.openCard(last: false) }

        hosting = NSHostingController(rootView: PanelView(store: store))
        popover.behavior = .transient
        popover.appearance = NSAppearance(named: .darkAqua)
        popover.contentViewController = hosting
        // İzin uyarısı görünüp kayboldukça pencerenin boyu uysun.
        watcher = store.objectWillChange.sink { [weak self] _ in
            DispatchQueue.main.async { self?.fitPopover() }
        }

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let button = statusItem.button {
            let image = Bundle.main.url(forResource: "menu", withExtension: "png").flatMap { NSImage(contentsOf: $0) }
            image?.size = NSSize(width: 18, height: 18)
            button.image = image
            button.imagePosition = .imageLeading
            button.toolTip = "Tuş Sesi"
            button.target = self
            button.action = #selector(togglePanel)
        }
        if summaryReady { announceSummary() }

        let typist = Typist(player: store.player, stats: stats)
        keyTap = KeyTap(typist: typist, onPermitted: { [weak self] in self?.store.permitted = true })
        keyTap.start()
        if store.lcd { lcd.setVisible(true) }

        Timer.scheduledTimer(timeInterval: 30, target: self, selector: #selector(autosave), userInfo: nil, repeats: true)
        Timer.scheduledTimer(timeInterval: 0.4, target: self, selector: #selector(refreshPanel), userInfo: nil, repeats: true)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { self.showPanel() }
    }

    func applicationWillTerminate(_ notification: Notification) { store.stats.save() }

    @objc private func autosave() { store.stats.save() }

    @objc private func refreshPanel() {
        if popover.isShown { store.refreshStats() }
    }

    private func loadSample() -> [Float] {
        guard let url = Bundle.main.url(forResource: "click", withExtension: "f32"),
              let data = try? Data(contentsOf: url) else { fatalError("click.f32 bulunamadı") }
        var sample = [Float](repeating: 0, count: data.count / MemoryLayout<Float>.size)
        _ = sample.withUnsafeMutableBytes { data.copyBytes(to: $0) }
        return sample
    }

    // Hafta bitince menü çubuğunda "Özet hazır" yazar; tıklayınca geçen haftanın kartı açılır.
    private func announceSummary() {
        summaryReady = true
        statusItem?.button?.title = " Özet hazır"
    }

    @MainActor private func openCard(last: Bool) {
        popover.performClose(nil)
        card.open(last: last)
    }

    private func fitPopover() {
        let size = hosting.view.fittingSize
        if size.height > 0 && popover.contentSize != size { popover.contentSize = size }
    }

    @MainActor @objc private func togglePanel() {
        if summaryReady {
            summaryReady = false
            statusItem.button?.title = ""
            openCard(last: true)
        } else if popover.isShown {
            popover.performClose(nil)
        } else {
            showPanel()
        }
    }

    private func showPanel() {
        guard let button = statusItem.button else { return }
        store.refreshStats()
        fitPopover()
        NSApp.activate(ignoringOtherApps: true)
        popover.show(relativeTo: button.bounds, of: button, preferredEdge: .minY)
    }
}
