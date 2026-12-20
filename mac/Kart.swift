// Haftalık özet kartı: haftanın toplamı, günleri ve birkaç eğlenceli sayı. Görsel olarak kopyalanabilir.
import AppKit
import SwiftUI

// Çerçevesiz pencere; klavyeyi alabilir ve Esc ile kapanır.
final class CardWindow: NSPanel {
    override var canBecomeKey: Bool { true }
    override func cancelOperation(_ sender: Any?) { orderOut(nil) }
}

@MainActor
final class WeekCard {
    private let stats: Stats
    private let store: Store
    private let art: NSImage?
    private let window: CardWindow

    init(store: Store) {
        self.store = store
        stats = store.stats
        art = Bundle.main.url(forResource: "kart", withExtension: "jpg").flatMap { NSImage(contentsOf: $0) }
        window = CardWindow(contentRect: NSRect(x: 0, y: 0, width: 360, height: 700), styleMask: [.borderless], backing: .buffered, defer: true)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = true
        window.level = .floating
        window.isMovableByWindowBackground = true
        window.hidesOnDeactivate = false
        window.isReleasedWhenClosed = false
    }

    func open(last: Bool) {
        show(last: last)
        window.center()
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    private func show(last: Bool) {
        let lastWeek = stats.last
        let showingLast = last && lastWeek != nil
        let week = showingLast ? lastWeek! : stats.current
        let card = CardView(week: week, isLast: showingLast, theme: store.theme, art: art)
        let view = CardFrame(card: card, hasOther: lastWeek != nil,
                             onOther: { [weak self] in DispatchQueue.main.async { self?.show(last: !showingLast) } },
                             onCopy: { [weak self] in self?.copy(card) ?? false },
                             onClose: { [weak self] in self?.window.orderOut(nil) })
        let hosting = NSHostingView(rootView: view)
        let size = hosting.fittingSize
        // Üst kenar yerinde kalsın; yalnızca boy değişsin.
        let top = window.frame.maxY
        window.contentView = hosting
        window.setFrame(NSRect(x: window.frame.minX, y: top - size.height, width: size.width, height: size.height), display: true)
    }

    private func copy(_ card: CardView) -> Bool {
        let hosting = NSHostingView(rootView: card)
        hosting.frame = NSRect(origin: .zero, size: hosting.fittingSize)
        // Görünmeyen bir pencere: yerleşim ve ekran çözünürlüğü doğru hesaplansın.
        let offscreen = NSWindow(contentRect: hosting.frame, styleMask: [.borderless], backing: .buffered, defer: false)
        offscreen.isReleasedWhenClosed = false
        offscreen.contentView = hosting
        hosting.layoutSubtreeIfNeeded()
        guard let rep = hosting.bitmapImageRepForCachingDisplay(in: hosting.bounds) else { return false }
        hosting.cacheDisplay(in: hosting.bounds, to: rep)
        let image = NSImage(size: hosting.bounds.size)
        image.addRepresentation(rep)
        NSPasteboard.general.clearContents()
        return NSPasteboard.general.writeObjects([image])
    }
}

private struct CardFrame: View {
    let card: CardView
    let hasOther: Bool
    let onOther: () -> Void
    let onCopy: () -> Bool
    let onClose: () -> Void
    @State private var copied = false

    init(card: CardView, hasOther: Bool, onOther: @escaping () -> Void, onCopy: @escaping () -> Bool, onClose: @escaping () -> Void) {
        self.card = card
        self.hasOther = hasOther
        self.onOther = onOther
        self.onCopy = onCopy
        self.onClose = onClose
    }

    private var theme: Theme { card.theme }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: theme.radius(16))
        return VStack(spacing: 0) {
            card
            buttons
        }
        .frame(width: 360)
        .background(theme.back)
        .overlay(scanlines)
        .clipShape(shape)
        .overlay(shape.stroke(theme.line, lineWidth: 1))
    }

    @ViewBuilder private var scanlines: some View {
        if theme.hacker { Scanlines() }
    }

    private var buttons: some View {
        VStack(alignment: .trailing, spacing: 8) {
            HStack(spacing: 6) {
                Button(action: { copied = onCopy() }) {
                    Text(copied ? "Kopyalandı" : "Kartı kopyala").font(theme.font(13, .semibold))
                }
                .buttonStyle(CapStyle(theme: theme, picked: true, on: true, color: theme.accent, glow: 16))
                if hasOther {
                    Button(action: onOther) {
                        Text(card.isLast ? "Bu hafta" : "Geçen hafta").font(theme.font(13, .semibold))
                    }
                    .buttonStyle(CapStyle(theme: theme, picked: false, on: true, color: theme.accent, glow: 0))
                }
            }
            .frame(height: 40)
            Button(action: onClose) {
                Text("Kapat").font(theme.font(14, .semibold)).foregroundColor(theme.quiet)
                    .frame(height: 44).contentShape(Rectangle())
            }
            .buttonStyle(PlainButtonStyle())
        }
        .padding(EdgeInsets(top: 6, leading: 24, bottom: 6, trailing: 24))
    }
}

struct CardView: View {
    let week: Week
    let isLast: Bool
    let theme: Theme
    let art: NSImage?

    private static let shortDays = ["Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz"]
    private static let keyTravel = 0.004 // metre: bir tuşun yaklaşık yolu

    var body: some View {
        ZStack(alignment: .top) {
            picture
            VStack(alignment: .leading, spacing: 0) {
                Text((isLast ? "Geçen hafta, " : "Bu hafta, ") + range).font(theme.font(14, .semibold)).foregroundColor(theme.label)
                Text(formatted(week.total)).font(theme.font(54, .bold)).foregroundColor(theme.accent)
                    .lineLimit(1).minimumScaleFactor(0.6)
                    .shadow(color: theme.accent.opacity(0.45), radius: 11)
                Text(week.total == 0 ? "Henüz tuşa basmadın" : "kez tuşa bastın").font(theme.font(18, .semibold)).foregroundColor(theme.ink)
                chart.padding(.vertical, 16)
                ForEach(facts, id: \.self) { fact in
                    Text(fact).font(theme.font(14, .medium)).foregroundColor(theme.ink)
                        .fixedSize(horizontal: false, vertical: true).padding(.bottom, 7)
                }
                Text("Tuş Sesi  @engerekliyim").font(theme.font(12, .medium)).foregroundColor(theme.label).padding(.top, 8)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(EdgeInsets(top: 226, leading: 24, bottom: 14, trailing: 24))
        }
        .frame(width: 360)
        .background(theme.back)
    }

    @ViewBuilder private var picture: some View {
        if let art = art {
            Image(nsImage: art).resizable().aspectRatio(contentMode: .fill)
                .frame(width: 360, height: 250).clipped()
                .mask(LinearGradient(gradient: Gradient(stops: [
                    Gradient.Stop(color: .black, location: 0.6), Gradient.Stop(color: .clear, location: 1)
                ]), startPoint: .top, endPoint: .bottom))
        }
    }

    private var chart: some View {
        let most = max(1, week.days.max() ?? 1)
        return HStack(alignment: .bottom, spacing: 0) {
            ForEach(0..<7, id: \.self) { i in
                bar(i, most: most)
            }
        }
        .frame(height: 104, alignment: .bottom)
    }

    private func bar(_ i: Int, most: Int) -> some View {
        let n = week.days[i]
        let best = n == most
        let height: CGFloat = n == 0 ? 3 : 5 + 59 * CGFloat(n) / CGFloat(most)
        let count = n == 0 ? " " : (n < 100_000 ? formatted(n) : "\(n / 1000) bin")
        return VStack(spacing: 0) {
            Text(count).font(theme.font(11, .semibold)).foregroundColor(best ? theme.accent : theme.label)
                .lineLimit(1).minimumScaleFactor(0.7)
            RoundedRectangle(cornerRadius: theme.radius(4)).fill(best ? theme.accent : theme.dim)
                .frame(height: height).padding(EdgeInsets(top: 3, leading: 7, bottom: 5, trailing: 7))
            Text(CardView.shortDays[i]).font(theme.font(12, .medium)).foregroundColor(best ? theme.ink : theme.label)
        }
        .frame(maxWidth: .infinity)
    }

    private func text(_ date: Date, _ format: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "tr_TR")
        f.dateFormat = format
        return f.string(from: date)
    }

    private func day(_ offset: Int) -> Date {
        Calendar(identifier: .gregorian).date(byAdding: .day, value: offset, to: week.startDate) ?? week.startDate
    }

    private var range: String {
        let start = day(0), end = day(6)
        let sameMonth = text(start, "M") == text(end, "M")
        return (sameMonth ? text(start, "d") + "–" : text(start, "d MMMM") + " – ") + text(end, "d MMMM")
    }

    private var facts: [String] {
        if week.total == 0 { return [] }
        let busiestDay = week.days.firstIndex(of: week.days.max() ?? 0) ?? 0
        let hour = week.hours.firstIndex(of: week.hours.max() ?? 0) ?? 0
        let span = String(format: "%02d.00–%02d.00", hour, (hour + 1) % 24)
        var lines = ["En yoğun gün \(text(day(busiestDay), "EEEE")), en yoğun saat \(span)"]

        let metres = Double(week.total) * CardView.keyTravel
        let distance = metres < 10 ? String(format: "%.1f", metres).replacingOccurrences(of: ".", with: ",") : formatted(Int(metres))
        lines.append("Tuşları toplam yaklaşık \(distance) metre aşağı ittin")

        var parts: [String] = []
        if week.deletes > 0 { parts.append("\(formatted(week.deletes)) kez sildin") }
        if week.undos > 0 { parts.append("\(formatted(week.undos)) kez geri aldın") }
        if week.copies > 0 { parts.append("\(formatted(week.copies)) kez kopyaladın") }
        if week.saves > 0 { parts.append("\(formatted(week.saves)) kez kaydettin") }
        if !parts.isEmpty { lines.append(parts.joined(separator: ", ")) }
        return lines
    }
}
