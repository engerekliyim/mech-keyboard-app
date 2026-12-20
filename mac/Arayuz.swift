// Menü çubuğundan açılan pencere ve ortak görünüm.
import AppKit
import SwiftUI

// MARK: - Ayarlar

final class Store: ObservableObject {
    let player: Player
    let stats: Stats
    private let defaults = UserDefaults.standard

    @Published var on = true { didSet { player.enabled = on } }
    @Published var permitted = false
    @Published private(set) var sound = Sound.punch
    @Published private(set) var volume = 70
    @Published private(set) var effects = false
    @Published private(set) var lcd = false
    @Published private(set) var today = 0
    @Published private(set) var todayIndex = 0
    @Published private(set) var days = [Int](repeating: 0, count: 7)

    var showWeek: () -> Void = {}
    var lcdChanged: (Bool) -> Void = { _ in }
    var styleChanged: () -> Void = {}

    var theme: Theme { Theme(hacker: sound == .hacker) }

    init(player: Player, stats: Stats) {
        self.player = player
        self.stats = stats
        sound = Sound(rawValue: defaults.integer(forKey: "switch")) ?? .punch
        volume = defaults.object(forKey: "volume") as? Int ?? 70
        effects = defaults.bool(forKey: "effects")
        lcd = defaults.bool(forKey: "lcd")
        player.sound = sound
        player.volume = Float(volume) / 100
        player.effects = effects
        refreshStats()
    }

    func pick(sound value: Sound) {
        sound = value
        player.sound = value
        defaults.set(value.rawValue, forKey: "switch")
        styleChanged()
        player.preview()
    }

    func pick(volume value: Int) {
        volume = value
        player.volume = Float(value) / 100
        defaults.set(value, forKey: "volume")
        player.preview()
    }

    func toggleEffects() {
        effects.toggle()
        player.effects = effects
        defaults.set(effects, forKey: "effects")
        if effects { player.play(.save) }
    }

    func setLcd(_ value: Bool) {
        lcd = value
        defaults.set(value, forKey: "lcd")
        lcdChanged(value)
    }

    func refreshStats() {
        let week = stats.current
        let index = stats.todayIndex
        if days != week.days { days = week.days }
        if todayIndex != index { todayIndex = index }
        if today != week.days[index] { today = week.days[index] }
    }
}

// MARK: - Görünüm

func rgb(_ value: Int) -> Color {
    let r = Double((value >> 16) & 255) / 255
    let g = Double((value >> 8) & 255) / 255
    let b = Double(value & 255) / 255
    return Color(red: r, green: g, blue: b)
}

func formatted(_ n: Int) -> String {
    let f = NumberFormatter()
    f.locale = Locale(identifier: "tr_TR")
    f.numberStyle = .decimal
    return f.string(from: NSNumber(value: n)) ?? String(n)
}

// Hacker sesi seçilince bütün pencereler yeşil-mor terminal görünümüne geçer.
struct Theme {
    let hacker: Bool

    private func pick(_ normal: Int, _ other: Int) -> Color { rgb(hacker ? other : normal) }
    var back: Color { pick(0x0F1412, 0x08040F) }
    var capFace: Color { pick(0x26302B, 0x180D29) }
    var capLine: Color { pick(0x3A4740, 0x5B2E91) }
    var edge: Color { pick(0x040605, 0x030106) }
    var dim: Color { pick(0x46544C, 0x4A3A66) }
    var ink: Color { pick(0xEAF2EE, 0xDCC8FF) }
    var darkInk: Color { rgb(0x04170C) }
    var label: Color { pick(0xA3B2AB, 0xB07CFF) }
    var line: Color { pick(0x26302B, 0x7A3FC4) }
    var accent: Color { pick(0x2BFF88, 0x39FF6A) }
    var quiet: Color { pick(0xC3CFC9, 0xB07CFF) }

    func radius(_ r: CGFloat) -> CGFloat { hacker ? 2 : r }
    func font(_ size: CGFloat, _ weight: Font.Weight) -> Font {
        .system(size: size, weight: weight, design: hacker ? .monospaced : .default)
    }

    func color(of sound: Sound) -> Color {
        switch sound {
        case .punch: return rgb(0xEAF2EE)
        case .blue: return rgb(0x3DA5FF)
        case .red: return rgb(0xFF5A5F)
        case .green: return rgb(0x2BFF88)
        case .typewriter: return rgb(0xFFD9A0)
        case .melodic: return rgb(0xFFC72B)
        case .hacker: return rgb(0xB56CFF)
        }
    }
}

// Basılınca çöken, seçiliyken ışıldayan klavye tuşu.
struct CapStyle: ButtonStyle {
    var theme: Theme
    var picked: Bool
    var on: Bool
    var color: Color
    var glow: CGFloat
    var radius: CGFloat = 8
    var litLegend = false

    func makeBody(configuration: Configuration) -> some View {
        let lit = picked && on
        let shape = RoundedRectangle(cornerRadius: theme.radius(radius))
        let offset: CGFloat = configuration.isPressed ? 5 : (picked ? 4 : 0)
        let fill: Color = lit ? color : (picked ? theme.dim : theme.capFace)
        let text: Color = lit ? theme.darkInk : (litLegend ? color : theme.ink)
        let border: Color = theme.hacker && !lit ? theme.capLine : Color.clear
        return configuration.label
            .foregroundColor(text)
            .shadow(color: litLegend ? color : Color.clear, radius: 5)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(shape.fill(fill))
            .overlay(shape.stroke(border, lineWidth: 1))
            .offset(y: offset)
            .background(shape.fill(theme.edge).offset(y: 6))
            .background(halo(shape, lit: lit).offset(y: offset))
            .contentShape(shape)
    }

    private func halo(_ shape: RoundedRectangle, lit: Bool) -> some View {
        shape.fill(lit ? color : Color.clear)
            .shadow(color: lit ? color.opacity(0.6) : Color.clear, radius: glow * 0.2)
            .shadow(color: lit ? color.opacity(0.4) : Color.clear, radius: glow * 0.5)
    }
}

// Hacker görünümündeki yatay tarama çizgileri.
struct Scanlines: View {
    var body: some View {
        GeometryReader { geometry in
            Path { path in
                for y in stride(from: CGFloat(0), to: geometry.size.height, by: 3) {
                    path.addRect(CGRect(x: 0, y: y, width: geometry.size.width, height: 1))
                }
            }
            .fill(Color.black.opacity(0.31))
        }
        .allowsHitTesting(false)
    }
}

struct Cursor: View {
    let color: Color
    @State private var visible = true

    init(color: Color) { self.color = color }

    var body: some View {
        Rectangle().fill(color).frame(width: 10, height: 18).opacity(visible ? 1 : 0)
            .onReceive(Timer.publish(every: 0.5, on: .main, in: .common).autoconnect()) { _ in visible.toggle() }
    }
}

// MARK: - Pencere

struct PanelView: View {
    @ObservedObject var store: Store

    private var theme: Theme { store.theme }
    // Işıma, seçili ses düzeyiyle birlikte güçlenir.
    private var glow: CGFloat { 14 + CGFloat(store.volume) * 0.22 }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            title
            power
            sounds
            modes
            volumes
            week
            footer
            if !store.permitted { permission }
        }
        .padding(EdgeInsets(top: 16, leading: 20, bottom: 8, trailing: 20))
        .frame(width: 312)
        .fixedSize(horizontal: false, vertical: true)
        .background(theme.back)
        .overlay(scanlines)
    }

    @ViewBuilder private var scanlines: some View {
        if theme.hacker { Scanlines() }
    }

    private func label(_ text: String) -> some View {
        Text(text).font(theme.font(14, .semibold)).foregroundColor(theme.label).frame(height: 18)
    }

    private var title: some View {
        HStack(spacing: 4) {
            Text(theme.hacker ? "> tuş_sesi" : "Tuş Sesi").font(theme.font(18, .bold))
                .foregroundColor(theme.hacker ? theme.accent : theme.ink)
            if theme.hacker { Cursor(color: theme.accent) }
        }
        .frame(height: 24).padding(.bottom, 12)
    }

    private var power: some View {
        Button(action: { store.on.toggle() }) {
            HStack {
                Text(store.on ? "Açık" : "Kapalı").font(theme.font(22, .bold))
                Spacer()
                Image(systemName: store.on ? "speaker.wave.2" : "speaker.slash").font(.system(size: 22, weight: .medium))
            }
            .padding(.horizontal, 20)
        }
        .buttonStyle(CapStyle(theme: theme, picked: store.on, on: store.on, color: theme.accent, glow: glow, radius: 12))
        .frame(height: 60).padding(.bottom, 20)
    }

    private var sounds: some View {
        VStack(alignment: .leading, spacing: 0) {
            label("Ses").padding(.bottom, 6)
            soundRow([.punch, .blue, .red, .green]).padding(.bottom, 12)
            soundRow([.typewriter, .melodic, .hacker]).padding(.bottom, 18)
        }
    }

    private func soundRow(_ row: [Sound]) -> some View {
        HStack(spacing: 6) {
            ForEach(row, id: \.rawValue) { sound in
                Button(action: { store.pick(sound: sound) }) { Text(sound.name).font(theme.font(13, .semibold)) }
                    .buttonStyle(CapStyle(theme: theme, picked: sound == store.sound, on: store.on,
                                          color: theme.color(of: sound), glow: glow * 0.75))
            }
        }
        .frame(height: 40)
    }

    private var modes: some View {
        HStack(spacing: 6) {
            Button(action: { store.toggleEffects() }) { modeText("Masaüstü\nSes Efektleri") }
                .buttonStyle(CapStyle(theme: theme, picked: store.effects, on: store.on, color: theme.accent, glow: glow * 0.75))
            Button(action: { store.setLcd(!store.lcd) }) { modeText("Masaüstü\nLCD") }
                .buttonStyle(CapStyle(theme: theme, picked: store.lcd, on: true, color: theme.accent, glow: glow * 0.75))
        }
        .frame(height: 50).padding(.bottom, 18)
    }

    private func modeText(_ text: String) -> some View {
        Text(text).font(theme.font(13, .semibold)).multilineTextAlignment(.center)
    }

    private var volumes: some View {
        let steps = [15, 30, 50, 70, 100]
        return VStack(alignment: .leading, spacing: 0) {
            label("Ses düzeyi (%)")
            HStack(alignment: .bottom, spacing: 6) {
                ForEach(0..<steps.count, id: \.self) { i in
                    Button(action: { store.pick(volume: steps[i]) }) { Text(String(steps[i])).font(theme.font(15, .semibold)) }
                        .buttonStyle(CapStyle(theme: theme, picked: steps[i] == store.volume, on: store.on, color: theme.accent,
                                              glow: glow * 0.75, litLegend: store.on && steps[i] < store.volume))
                        .frame(height: 36 + CGFloat(i) * 4)
                }
            }
            .frame(height: 58, alignment: .bottom).padding(.bottom, 18)
        }
    }

    // Bugünün sayısı ve haftanın çubukları; tıklayınca haftalık kart açılır.
    private var week: some View {
        Button(action: { store.showWeek() }) {
            HStack {
                VStack(alignment: .leading, spacing: 0) {
                    Text(formatted(store.today)).font(theme.font(22, .bold))
                    Text("tuş, bugün").font(theme.font(12, .medium)).foregroundColor(theme.label)
                }
                Spacer()
                HStack(alignment: .bottom, spacing: 5) {
                    ForEach(0..<7, id: \.self) { i in
                        RoundedRectangle(cornerRadius: theme.radius(3))
                            .fill(i == store.todayIndex ? theme.accent : theme.dim)
                            .frame(width: 9, height: barHeight(i))
                    }
                }
                .frame(height: 34, alignment: .bottom)
            }
            .padding(.horizontal, 16)
        }
        .buttonStyle(CapStyle(theme: theme, picked: false, on: true, color: theme.accent, glow: 0))
        .accessibilityLabel("Haftalık özeti aç")
        .frame(height: 60).padding(.bottom, 10)
    }

    private func barHeight(_ i: Int) -> CGFloat {
        let most = max(1, store.days.max() ?? 1)
        return store.days[i] == 0 ? 3 : 5 + 29 * CGFloat(store.days[i]) / CGFloat(most)
    }

    private var footer: some View {
        HStack {
            Text("@engerekliyim").font(theme.font(12, .medium)).foregroundColor(theme.dim) // bilerek silik
            Spacer()
            Button(action: { NSApp.terminate(nil) }) {
                Text("Programdan çık").font(theme.font(14, .semibold)).foregroundColor(theme.quiet)
                    .frame(height: 44).contentShape(Rectangle())
            }
            .buttonStyle(PlainButtonStyle())
        }
    }

    private var permission: some View {
        Button(action: openPrivacySettings) {
            Text("Tuşları duyabilmem için Giriş İzleme izni gerekiyor. Ayarları aç")
                .font(theme.font(13, .semibold)).foregroundColor(rgb(0xFFC72B))
                .multilineTextAlignment(.leading).fixedSize(horizontal: false, vertical: true)
                .contentShape(Rectangle())
        }
        .buttonStyle(PlainButtonStyle()).padding(.bottom, 10)
    }

    private func openPrivacySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent") {
            NSWorkspace.shared.open(url)
        }
    }
}
