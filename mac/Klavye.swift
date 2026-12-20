// Tuşları dinler, sayar ve hangi sesin çalınacağına karar verir.
import AppKit

final class Typist {
    private let player: Player
    private let stats: Stats
    private var selectedAll = Date.distantPast
    private var effectKey: Int?
    private var regularApps = Set<pid_t>()

    init(player: Player, stats: Stats) {
        self.player = player
        self.stats = stats
        watchApps()
    }

    // command: ⌘ basılıyken tuşun harfi (klavye düzenine göre), değilse nil.
    func press(vk: Int, scan: Int, command: String?) {
        stats.press(action(vk, command))
        let effect = detect(vk, command)
        if player.effects, let effect = effect {
            effectKey = vk
            player.play(effect)
        } else {
            player.press(vk: vk, scan: scan)
        }
    }

    func release(vk: Int) {
        if effectKey == vk { effectKey = nil } else { player.release(vk: vk) }
    }

    private func isDelete(_ vk: Int) -> Bool { vk == 0x08 || vk == 0x2E }

    private func action(_ vk: Int, _ command: String?) -> Action {
        if isDelete(vk) { return .delete }
        switch command {
        case "c": return .copy
        case "z": return .undo
        case "s": return .save
        default: return .other
        }
    }

    private func detect(_ vk: Int, _ command: String?) -> Effect? {
        if [0x10, 0x11, 0x12, 0x5B].contains(vk) { return nil } // yalnız başına değiştirici tuşlar
        // ⌘A'dan hemen sonra silmek "her şeyi silmek" sayılır.
        let all = Date().timeIntervalSince(selectedAll) < 8
        if command == "a" { selectedAll = Date(); return nil }
        if command == "c" { return .copy } // kopyalamak seçimi bozmaz
        selectedAll = .distantPast
        if all && (isDelete(vk) || command == "x") { return .shred }
        if vk == 0x08 { return .erase }
        switch command {
        case "v": return .paste
        case "z": return .undo
        case "s": return .save
        default: return nil
        }
    }

    // Kapanan uygulamanın türü artık sorulamayabilir; Dock'ta görünenleri önceden not al.
    private func watchApps() {
        for app in NSWorkspace.shared.runningApplications { remember(app) }
        let center = NSWorkspace.shared.notificationCenter
        center.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] note in
            if let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication { self?.remember(app) }
        }
        center.addObserver(forName: NSWorkspace.didTerminateApplicationNotification, object: nil, queue: .main) { [weak self] note in
            guard let self = self,
                  let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
                  self.regularApps.remove(app.processIdentifier) != nil, self.player.effects else { return }
            self.player.play(.door)
        }
    }

    private func remember(_ app: NSRunningApplication) {
        if app.activationPolicy == .regular { regularApps.insert(app.processIdentifier) }
    }
}

// Yalnızca dinler; tuşları değiştiremez ve engelleyemez.
final class KeyTap {
    private let typist: Typist
    private let onPermitted: () -> Void
    private var tap: CFMachPort?

    init(typist: Typist, onPermitted: @escaping () -> Void) {
        self.typist = typist
        self.onPermitted = onPermitted
    }

    func start() {
        if !CGPreflightListenEventAccess() { _ = CGRequestListenEventAccess() }
        attempt()
    }

    // İzin verilene kadar iki saniyede bir yeniden dener.
    private func attempt() {
        if CGPreflightListenEventAccess() && install() {
            onPermitted()
            return
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in self?.attempt() }
    }

    private func install() -> Bool {
        let types: [CGEventType] = [.keyDown, .keyUp, .flagsChanged]
        var mask: CGEventMask = 0
        for type in types { mask |= CGEventMask(1) << CGEventMask(type.rawValue) }
        let callback: CGEventTapCallBack = { _, type, event, context in
            if let context = context {
                Unmanaged<KeyTap>.fromOpaque(context).takeUnretainedValue().handle(type, event)
            }
            return Unmanaged.passUnretained(event)
        }
        guard let port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly,
                                           eventsOfInterest: mask, callback: callback,
                                           userInfo: Unmanaged.passUnretained(self).toOpaque()) else { return false }
        tap = port
        let source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, port, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
        CGEvent.tapEnable(tap: port, enable: true)
        return true
    }

    private func handle(_ type: CGEventType, _ event: CGEvent) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let tap = tap { CGEvent.tapEnable(tap: tap, enable: true) }
            return
        }
        let code = Int(event.getIntegerValueField(.keyboardEventKeycode))
        let key = KeyTap.keys[code] ?? (vk: 0x100 + code, scan: code)
        switch type {
        case .keyDown:
            // Basılı tutunca oluşan tekrarlar ses çıkarmaz.
            if event.getIntegerValueField(.keyboardEventAutorepeat) != 0 { return }
            let command = event.flags.contains(.maskCommand) ? NSEvent(cgEvent: event)?.characters?.lowercased() : nil
            typist.press(vk: key.vk, scan: key.scan, command: command)
        case .keyUp:
            typist.release(vk: key.vk)
        case .flagsChanged:
            if code == 57 { // caps lock her basışta tek olay gönderir
                typist.press(vk: key.vk, scan: key.scan, command: nil)
            } else if let flag = KeyTap.modifiers[code] {
                if event.flags.contains(flag) {
                    typist.press(vk: key.vk, scan: key.scan, command: nil)
                } else {
                    typist.release(vk: key.vk)
                }
            }
        default:
            break
        }
    }

    private static let modifiers: [Int: CGEventFlags] = [
        56: .maskShift, 60: .maskShift, 59: .maskControl, 62: .maskControl,
        58: .maskAlternate, 61: .maskAlternate, 55: .maskCommand, 54: .maskCommand, 63: .maskSecondaryFn
    ]

    // Mac tuş kodu → Windows tuş kodu ve klavyedeki yeri; böylece her tuş iki sistemde de aynı sesi verir.
    private static let keys: [Int: (vk: Int, scan: Int)] = {
        var map: [Int: (vk: Int, scan: Int)] = [
            49: (0x20, 0x39), 36: (0x0D, 0x1C), 76: (0x0D, 0x1C), 51: (0x08, 0x0E), 117: (0x2E, 0x53), 48: (0x09, 0x0F),
            53: (0x1B, 0x01), 56: (0x10, 0x2A), 60: (0x10, 0x36), 59: (0x11, 0x1D), 62: (0x11, 0x1D),
            58: (0x12, 0x38), 61: (0x12, 0x38), 57: (0x14, 0x3A), 55: (0x5B, 0x5B), 54: (0x5B, 0x5C),
            50: (0xC0, 0x29), 42: (0xDC, 0x2B), 10: (0xE2, 0x56)
        ]
        // Her sıra soldan sağa: Mac kodları, Windows kodları ve sıranın ilk tuşunun yeri.
        let letters: (String) -> [Int] = { text in text.unicodeScalars.map { Int($0.value) } }
        let rows: [(codes: [Int], vks: [Int], first: Int)] = [
            ([18, 19, 20, 21, 23, 22, 26, 28, 25, 29, 27, 24], letters("1234567890") + [0xBD, 0xBB], 0x02),
            ([12, 13, 14, 15, 17, 16, 32, 34, 31, 35, 33, 30], letters("QWERTYUIOP") + [0xDB, 0xDD], 0x10),
            ([0, 1, 2, 3, 5, 4, 38, 40, 37, 41, 39], letters("ASDFGHJKL") + [0xBA, 0xDE], 0x1E),
            ([6, 7, 8, 9, 11, 45, 46, 43, 47, 44], letters("ZXCVBNM") + [0xBC, 0xBE, 0xBF], 0x2C)
        ]
        for row in rows {
            for (i, code) in row.codes.enumerated() { map[code] = (vk: row.vks[i], scan: row.first + i) }
        }
        return map
    }()
}
