// Masaüstü LCD: çıkan seslerin dalgasını gösteren, hep üstte kalan küçük ekran. Sürükleyerek taşınır.
import AppKit

private func nsColor(_ value: Int, _ alpha: CGFloat = 1) -> NSColor {
    NSColor(srgbRed: CGFloat((value >> 16) & 255) / 255, green: CGFloat((value >> 8) & 255) / 255,
            blue: CGFloat(value & 255) / 255, alpha: alpha)
}

final class LcdView: NSView {
    static let columns = 84
    static let rows = 24
    static let cell: CGFloat = 3
    static let margin: CGFloat = 11
    static let size = NSSize(width: CGFloat(columns) * cell + 2 * margin, height: CGFloat(rows) * cell + 36)

    private let store: Store
    private var low = [Float](repeating: 0, count: LcdView.columns)
    private var high = [Float](repeating: 0, count: LcdView.columns)
    private var drawn = -1
    private var blank = false // ekranda şu an düz çizgi mi var

    init(store: Store) {
        self.store = store
        super.init(frame: NSRect(origin: .zero, size: LcdView.size))
    }

    required init?(coder: NSCoder) { fatalError("kullanılmıyor") }

    override var isFlipped: Bool { true }
    override var mouseDownCanMoveWindow: Bool { true }

    func tick() {
        let wave = store.player.wave(columns: LcdView.columns)
        if wave.count == drawn { return }
        drawn = wave.count
        low = wave.low
        high = wave.high
        let silent = !zip(low, high).contains { $0.1 - $0.0 >= 0.002 }
        if silent && blank { return } // sessizken boşuna çizme
        blank = silent
        needsDisplay = true
    }

    // Kısık sesler de görünsün diye karekökle büyütülür.
    private func reach(_ v: Float) -> Int {
        let half = LcdView.rows / 2
        return min(half - 1, Int(max(0, v).squareRoot() * Float(half)))
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let context = NSGraphicsContext.current?.cgContext else { return }
        let hacker = store.sound == .hacker
        let accent = nsColor(hacker ? 0x39FF6A : 0x2BFF88)

        let corner: CGFloat = hacker ? 2 : 10
        let frame = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: corner, yRadius: corner)
        nsColor(hacker ? 0x08040F : 0x0F1412).setFill()
        frame.fill()
        nsColor(hacker ? 0x7A3FC4 : 0x26302B).setStroke()
        frame.stroke()

        // Her nokta ayrı bir hücre; aradaki ince boşluk gerçek LCD hissi verir.
        var off: [CGRect] = [], lit: [CGRect] = [], tip: [CGRect] = []
        let cell = LcdView.cell, margin = LcdView.margin, mid = LcdView.rows / 2
        for x in 0..<LcdView.columns {
            let top = mid - reach(high[x]), bottom = mid + reach(-low[x])
            for y in 0..<LcdView.rows {
                let rect = CGRect(x: margin + CGFloat(x) * cell, y: margin + CGFloat(y) * cell, width: cell - 0.8, height: cell - 0.8)
                if y < top || y > bottom {
                    off.append(rect)
                } else if abs(y - mid) > 5 {
                    tip.append(rect)
                } else {
                    lit.append(rect)
                }
            }
        }
        context.setFillColor(nsColor(hacker ? 0x120A1F : 0x131B17).cgColor)
        context.fill(off)
        context.setFillColor(accent.cgColor)
        context.fill(lit)
        context.setFillColor(nsColor(hacker ? 0xB56CFF : 0x9CFFC8).cgColor)
        context.fill(tip)

        let font = hacker ? NSFont.monospacedSystemFont(ofSize: 11, weight: .semibold) : NSFont.systemFont(ofSize: 11, weight: .semibold)
        let mode = store.on ? store.sound.name : "Ses kapalı"
        let y = margin + CGFloat(LcdView.rows) * cell + 4
        (mode as NSString).draw(at: NSPoint(x: margin, y: y), withAttributes: [.font: font, .foregroundColor: accent])
        let count = "bugün " + formatted(store.stats.today) as NSString
        let style: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: nsColor(hacker ? 0xB07CFF : 0xA3B2AB)]
        count.draw(at: NSPoint(x: bounds.width - margin - count.size(withAttributes: style).width, y: y), withAttributes: style)
    }
}

@MainActor
final class Lcd: NSObject {
    private let store: Store
    private let view: LcdView
    private let window: NSPanel
    private var frames: Timer?
    private var upkeep: Timer?

    init(store: Store) {
        self.store = store
        view = LcdView(store: store)
        // nonactivatingPanel: tıklayınca yazdığın uygulamadan odak çalmaz.
        window = NSPanel(contentRect: NSRect(origin: .zero, size: LcdView.size), styleMask: [.borderless, .nonactivatingPanel],
                         backing: .buffered, defer: true)
        super.init()
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.hidesOnDeactivate = false
        window.isReleasedWhenClosed = false
        window.isMovableByWindowBackground = true
        window.level = .statusBar
        // Bütün masaüstlerinde ve tam ekran uygulamaların üstünde de görünsün.
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        window.contentView = view

        let menu = NSMenu()
        let close = NSMenuItem(title: "LCD'yi kapat", action: #selector(turnOff), keyEquivalent: "")
        close.target = self
        menu.addItem(close)
        view.menu = menu

        place()
        NotificationCenter.default.addObserver(self, selector: #selector(moved), name: NSWindow.didMoveNotification, object: window)
    }

    // Kayıtlı yer artık bir ekranda değilse (monitör çıkarılmışsa) sağ üst köşe kullanılır.
    private func place() {
        if let saved = UserDefaults.standard.string(forKey: "lcdOrigin") {
            let origin = NSPointFromString(saved)
            let center = NSPoint(x: origin.x + LcdView.size.width / 2, y: origin.y + LcdView.size.height / 2)
            if NSScreen.screens.contains(where: { $0.frame.contains(center) }) {
                window.setFrameOrigin(origin)
                return
            }
        }
        guard let area = NSScreen.main?.visibleFrame else { return }
        window.setFrameOrigin(NSPoint(x: area.maxX - LcdView.size.width - 12, y: area.maxY - LcdView.size.height - 12))
    }

    func setVisible(_ visible: Bool) {
        frames?.invalidate()
        upkeep?.invalidate()
        guard visible else {
            window.orderOut(nil)
            return
        }
        window.orderFrontRegardless()
        restyle()
        let fast = Timer(timeInterval: 0.033, target: self, selector: #selector(tick), userInfo: nil, repeats: true)
        let slow = Timer(timeInterval: 1, target: self, selector: #selector(restyle), userInfo: nil, repeats: true)
        RunLoop.main.add(fast, forMode: .common)
        RunLoop.main.add(slow, forMode: .common)
        frames = fast
        upkeep = slow
    }

    @objc private func tick() { view.tick() }
    @objc func restyle() { view.needsDisplay = true }

    @objc private func moved() { UserDefaults.standard.set(NSStringFromPoint(window.frame.origin), forKey: "lcdOrigin") }
    @objc private func turnOff() { store.setLcd(false) }
}
