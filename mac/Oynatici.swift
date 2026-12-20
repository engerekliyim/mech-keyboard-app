// Düşük gecikmeli, üst üste binebilen çalma ve LCD için dalga bilgisi.
import AVFoundation
import AudioToolbox
import CoreAudio

enum Sound: Int, CaseIterable {
    case punch, blue, red, green, typewriter, melodic, hacker

    var name: String { ["Punch", "Blue", "Red", "Green", "Daktilo", "Melodik", "Hacker"][rawValue] }
    var hasReleaseClick: Bool { self == .blue || self == .green }
}

final class Player {
    private final class Voice {
        let data: [Float]
        let step: Double
        let long: Bool
        var pos = 0.0
        var gain: Float
        var cut = false
        var finished = false

        init(data: [Float], step: Double, gain: Float, long: Bool) {
            self.data = data
            self.step = step
            self.gain = gain
            self.long = long
        }
    }

    private enum SoundID: Hashable {
        case key(Sound, vk: Int, release: Bool)
        case note(degree: Int)
        case effect(Effect)
    }

    private static let idleSeconds = 30.0
    private static let waveStep = 480 // LCD'de her sütun 10 ms
    private static let waveSize = 256

    private let sample: [Float]
    private let engine = AVAudioEngine()
    private var source: AVAudioSourceNode!
    private var lastPlay = Date()

    // voiceLock ile korunur; ses iş parçacığı da kullanır.
    private let voiceLock = NSLock()
    private var voices: [Voice] = []
    private var level: Float = 0.7
    private var waveMin = [Float](repeating: 0, count: Player.waveSize)
    private var waveMax = [Float](repeating: 0, count: Player.waveSize)
    private var waveCount = 0
    private var waveLow: Float = 0
    private var waveHigh: Float = 0
    private var waveFrames = 0

    private let cacheLock = NSLock()
    private var cache: [SoundID: [Float]] = [:]

    var enabled = true
    var sound = Sound.punch { didSet { prepare() } }
    var effects = false { didSet { prepare() } }
    var volume: Float = 0.7 {
        didSet {
            voiceLock.lock()
            level = volume
            voiceLock.unlock()
        }
    }

    init(sample: [Float]) {
        self.sample = sample
        let format = AVAudioFormat(standardFormatWithSampleRate: Clip.rate, channels: 2)!
        source = AVAudioSourceNode(format: format) { [unowned self] _, _, frameCount, bufferList -> OSStatus in
            self.fill(UnsafeMutableAudioBufferListPointer(bufferList), frames: Int(frameCount))
            return noErr
        }
        engine.attach(source)
        engine.connect(source, to: engine.mainMixerNode, format: format)

        // Küçük tampon = düşük gecikme.
        if let unit = engine.outputNode.audioUnit {
            var frames: UInt32 = 128
            AudioUnitSetProperty(unit, kAudioDevicePropertyBufferFrameSize, kAudioUnitScope_Global, 0,
                                 &frames, UInt32(MemoryLayout<UInt32>.size))
        }
        // Kulaklık takılınca ya da çıkış değişince motor durur; yeniden başlat.
        NotificationCenter.default.addObserver(forName: .AVAudioEngineConfigurationChange, object: engine, queue: .main) { [weak self] _ in
            self?.ensureRunning()
        }
        // Uzun süre yazılmazsa sesi duraklat; yoksa Mac'in uykuya geçmesini engeller.
        Timer.scheduledTimer(withTimeInterval: 5, repeats: true) { [weak self] _ in
            guard let self = self, self.engine.isRunning else { return }
            if Date().timeIntervalSince(self.lastPlay) > Player.idleSeconds { self.engine.pause() }
        }
        ensureRunning()
    }

    @discardableResult
    private func ensureRunning() -> Bool {
        if engine.isRunning { return true }
        do { try engine.start() } catch { return false }
        return true
    }

    // MARK: Ses önbelleği

    // Uzun sesleri önceden üretir ki ilk basışta gecikmesin.
    private func prepare() {
        cacheLock.lock()
        cache = cache.filter { entry in
            if case .effect = entry.key { return true }
            return false
        }
        cacheLock.unlock()
        let sound = self.sound, effects = self.effects
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            guard let self = self else { return }
            for vk in [0x0D, 0x20, 0x08, 0x46] { _ = self.data(for: self.id(sound, vk: vk, scan: 0x21, release: false)) }
            if effects { for effect in Effect.allCases { _ = self.data(for: .effect(effect)) } }
        }
    }

    private func id(_ sound: Sound, vk: Int, scan: Int, release: Bool) -> SoundID {
        sound == .melodic ? .note(degree: Sounds.degree(vk: vk, scan: scan)) : .key(sound, vk: vk, release: release)
    }

    private func data(for id: SoundID) -> [Float] {
        cacheLock.lock()
        let ready = cache[id]
        cacheLock.unlock()
        if let ready = ready { return ready }

        let made: [Float]
        switch id {
        case let .note(degree): made = Sounds.note(degree: degree)
        case let .effect(effect): made = Sounds.render(effect)
        case let .key(sound, vk, release):
            switch sound {
            case .typewriter: made = Sounds.typewriter(vk: vk)
            case .hacker: made = Sounds.hacker(vk: vk)
            default: made = Sounds.mechanical(sample, vk: vk, sound: sound, release: release)
            }
        }
        cacheLock.lock()
        cache[id] = made
        cacheLock.unlock()
        return made
    }

    // MARK: Çalma

    func press(vk: Int, scan: Int) {
        guard enabled else { return }
        // Notanın perdesi bozulmasın diye melodikte hız oynatılmaz.
        start(data(for: id(sound, vk: vk, scan: scan, release: false)),
              vary: sound == .melodic ? 0 : 0.01, exclusive: sound == .typewriter && vk == 0x0D)
    }

    // Yalnızca klikli switch'ler tuş bırakılırken de ses çıkarır.
    func release(vk: Int) {
        guard enabled, sound.hasReleaseClick else { return }
        start(data(for: .key(sound, vk: vk, release: true)), vary: 0.01, exclusive: false)
    }

    func play(_ effect: Effect) {
        guard enabled else { return }
        start(data(for: .effect(effect)), vary: 0.01, exclusive: true)
    }

    // Seçilen sesi kısaca dinletir.
    func preview() {
        switch sound {
        case .typewriter: sequence(0.11, [(0x46, 0x21), (0x4A, 0x24), (0x4B, 0x25), (0x0D, 0x1C)])
        case .hacker: sequence(0.09, [(0x46, 0x21), (0x4A, 0x24), (0x4B, 0x25), (0x0D, 0x1C)])
        case .melodic: sequence(0.15, [(0x5A, 0x2C), (0x58, 0x2D), (0x43, 0x2E), (0x56, 0x2F), (0x42, 0x30), (0x0D, 0x1C)])
        default:
            press(vk: 0x46, scan: 0x21)
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.09) { [weak self] in self?.release(vk: 0x46) }
        }
    }

    private func sequence(_ gap: Double, _ keys: [(vk: Int, scan: Int)]) {
        for (i, key) in keys.enumerated() {
            DispatchQueue.main.asyncAfter(deadline: .now() + gap * Double(i)) { [weak self] in
                self?.press(vk: key.vk, scan: key.scan)
            }
        }
    }

    // exclusive: uzun efektler üst üste binmez, yenisi öncekini keser.
    private func start(_ data: [Float], vary: Double, exclusive: Bool) {
        lastPlay = Date()
        guard ensureRunning() else { return }
        let voice = Voice(data: data, step: 1 + Double.random(in: -1...1) * vary, gain: Float.random(in: 0.9...1), long: exclusive)
        voiceLock.lock()
        if exclusive { for v in voices where v.long { v.cut = true } }
        if voices.count >= 32 { voices.removeFirst() }
        voices.append(voice)
        voiceLock.unlock()
    }

    // Ses iş parçacığında çalışır.
    private func fill(_ buffers: UnsafeMutableAudioBufferListPointer, frames: Int) {
        guard buffers.count >= 2,
              let left = buffers[0].mData?.assumingMemoryBound(to: Float.self),
              let right = buffers[1].mData?.assumingMemoryBound(to: Float.self) else { return }
        for i in 0..<frames {
            left[i] = 0
            right[i] = 0
        }
        voiceLock.lock()
        defer { voiceLock.unlock() }

        for v in voices {
            v.data.withUnsafeBufferPointer { d in
                let last = d.count / 2 - 1
                var pos = v.pos, gain = v.gain
                for i in 0..<frames {
                    let p = Int(pos)
                    if p >= last { v.finished = true; break }
                    if v.cut {
                        gain *= 0.995
                        if gain < 0.001 { v.finished = true; break }
                    }
                    let f = Float(pos - Double(p))
                    left[i] += gain * (d[2 * p] * (1 - f) + d[2 * p + 2] * f)
                    right[i] += gain * (d[2 * p + 1] * (1 - f) + d[2 * p + 3] * f)
                    pos += v.step
                }
                v.pos = pos
                v.gain = gain
            }
        }
        voices.removeAll { $0.finished }

        for i in 0..<frames {
            let l = Player.soft(left[i]), r = Player.soft(right[i])
            let mono = (l + r) / 2
            waveLow = min(waveLow, mono)
            waveHigh = max(waveHigh, mono)
            waveFrames += 1
            if waveFrames == Player.waveStep {
                waveMin[waveCount % Player.waveSize] = waveLow
                waveMax[waveCount % Player.waveSize] = waveHigh
                waveCount += 1
                waveFrames = 0
                waveLow = 0
                waveHigh = 0
            }
            left[i] = l * level
            right[i] = r * level
        }
    }

    // Üst üste binen sesler cızırdamasın diye tepeleri yumuşatır.
    private static func soft(_ x: Float) -> Float {
        let a = abs(x)
        if a < 0.7 { return x }
        let y = 0.7 + 0.3 * tanhf((a - 0.7) / 0.3)
        return x < 0 ? -y : y
    }

    // Son 'columns' sütunun (en alt, en üst) değerleri, eskiden yeniye; ses düzeyinden bağımsız.
    func wave(columns: Int) -> (count: Int, low: [Float], high: [Float]) {
        voiceLock.lock()
        defer { voiceLock.unlock() }
        var low = [Float](repeating: 0, count: columns), high = low
        for c in 0..<columns {
            let k = waveCount - columns + c
            if k >= 0 {
                low[c] = waveMin[k % Player.waveSize]
                high[c] = waveMax[k % Player.waveSize]
            }
        }
        return (waveCount, low, high)
    }
}
