// Kodla üretilen sesler; Windows sürümündeki Sesler.cs ile aynı hesaplar. Kayıt kullanılmaz.
import Foundation

enum Effect: Int, CaseIterable {
    case copy, paste, undo, save, erase, shred, door
}

struct SeededRandom: RandomNumberGenerator {
    private var state: UInt64
    init(_ seed: Int) { state = UInt64(truncatingIfNeeded: seed) &* 0x9E3779B97F4A7C15 &+ 0x1234567 }

    mutating func next() -> UInt64 {
        state = state &+ 0x9E3779B97F4A7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58476D1CE4E5B9
        z = (z ^ (z >> 27)) &* 0x94D049BB133111EB
        return z ^ (z >> 31)
    }

    mutating func unit() -> Double { Double(next() >> 11) / 9007199254740992.0 }
}

typealias Envelope = (Double) -> Double

// Üzerine gürültü, ton ve çınlama eklenen boş bir ses parçası (stereo, 48 kHz, kanallar sırayla).
final class Clip {
    static let rate = 48000.0
    private var data: [Float]
    private var rnd: SeededRandom

    init(_ seconds: Double, seed: Int) {
        data = [Float](repeating: 0, count: Int(seconds * Clip.rate) * 2)
        rnd = SeededRandom(seed)
    }

    // Zarflar: u, sesin başından sonuna 0..1.
    static let hit: Envelope = { exp(-6 * $0) }
    static let swell: Envelope = { sin(Double.pi * $0) }
    static let hold: Envelope = { min(1, min($0, 1 - $0) * 12) }

    private func add(_ i: Int, _ v: Double, _ pan: Double) {
        guard i >= 0, 2 * i + 1 < data.count else { return }
        data[2 * i] += Float(v * (1 - max(0, pan)))
        data[2 * i + 1] += Float(v * (1 + min(0, pan)))
    }

    // Bant geçiren süzgeçten geçen gürültü; merkez frekansı hz0'dan hz1'e kayar.
    func noise(_ at: Double, _ dur: Double, _ hz0: Double, _ hz1: Double, _ q: Double, _ amp: Double, _ env: Envelope, pan: Double = 0) {
        var s1 = 0.0, s2 = 0.0
        let k = 1 / q, gain = k * amp * q.squareRoot() * 3
        let n = Int(dur * Clip.rate), start = Int(at * Clip.rate)
        for i in 0..<n {
            let u = Double(i) / Double(n)
            let hz = min(hz0 * pow(hz1 / hz0, u), 18000)
            let g = tan(Double.pi * hz / Clip.rate)
            let x = rnd.unit() * 2 - 1
            let a = 1 / (1 + g * (g + k))
            let band = a * (s1 + g * (x - s2))
            let low = s2 + g * band
            s1 = 2 * band - s1
            s2 = 2 * low - s2
            add(start + i, band * gain * env(u), pan)
        }
    }

    // Sönen sinüs: metal, tahta ve zil çınlaması.
    func ring(_ at: Double, _ hz: Double, _ decay: Double, _ amp: Double, pan: Double = 0) {
        let n = Int(decay * 7 * Clip.rate), start = Int(at * Clip.rate)
        for i in 0..<n {
            let t = Double(i) / Clip.rate
            let attack = min(1, t / 0.0004)
            add(start + i, amp * attack * sin(2 * Double.pi * hz * t) * exp(-t / decay), pan)
        }
    }

    // Frekansı kayan ton; harmonics 1 ise sinüs, fazlası testere dişine yaklaşır (odd: kare dalga).
    func tone(_ at: Double, _ dur: Double, _ hz0: Double, _ hz1: Double, _ amp: Double, _ harmonics: Int, odd: Bool, _ env: Envelope, pan: Double = 0) {
        let n = Int(dur * Clip.rate), start = Int(at * Clip.rate)
        var phase = 0.0
        for i in 0..<n {
            let u = Double(i) / Double(n)
            let hz = hz0 * pow(hz1 / hz0, u)
            phase += 2 * Double.pi * hz / Clip.rate
            var v = 0.0
            for h in stride(from: 1, through: harmonics, by: odd ? 2 : 1) {
                let m = Double(h)
                if hz * m < 16000 { v += sin(phase * m) / m }
            }
            add(start + i, amp * v * env(u), pan)
        }
    }

    // Çekilmiş tel (Karplus-Strong).
    func pluck(_ at: Double, _ hz: Double, _ seconds: Double, _ amp: Double, pan: Double) {
        let blend = 0.35
        let period = Clip.rate / hz - blend
        let n = Int(period - 0.1), start = Int(at * Clip.rate), count = Int(seconds * Clip.rate)
        let frac = period - Double(n)
        let c = (1 - frac) / (1 + frac)
        let loss = pow(10, -3 / (hz * seconds))
        var raw = [Double](repeating: 0, count: n)
        var lp = 0.0
        for i in 0..<n {
            lp += 0.55 * (rnd.unit() * 2 - 1 - lp)
            raw[i] = lp
        }
        let offset = max(1, Int(Double(n) * 0.14)) // telin ucuna yakın çekiş: kanun parlaklığı
        var line = [Double](repeating: 0, count: n)
        for i in 0..<n { line[i] = raw[i] - raw[(i + n - offset) % n] }
        var prev = 0.0, apIn = 0.0, apOut = 0.0
        var k = 0
        for i in 0..<count {
            let x = line[k]
            let fade = min(1, Double(count - i) / 2400)
            add(start + i, x * amp * fade, pan)
            let f = loss * ((1 - blend) * x + blend * prev)
            prev = x
            apOut = c * f + apIn - c * apOut
            apIn = f
            line[k] = apOut
            k += 1
            if k == n { k = 0 }
        }
    }

    func done(_ level: Double) -> [Float] {
        var peak: Float = 0
        for v in data { peak = max(peak, abs(v)) }
        let gain = level / max(Double(peak), 1e-6)
        let n = data.count / 2
        for i in 0..<data.count {
            let fade = min(1, Double(n - 1 - i / 2) / 240)
            data[i] *= Float(gain * fade)
        }
        return data
    }
}

enum Sounds {
    private static func spread(_ key: Int, _ ratio: Double) -> Double {
        (Double(key) * ratio).truncatingRemainder(dividingBy: 1)
    }

    // MARK: Switch'ler (punch kaydından türetilir)

    static func mechanical(_ src: [Float], vk: Int, sound: Sound, release: Bool) -> [Float] {
        let rate = Clip.rate
        var pitch = 0.85 + 0.55 * spread(vk, 0.6180339887)
        var bright = 0.4 + 1.4 * spread(vk, 0.7548776662)
        var decay = 0.025 + 0.055 * spread(vk, 0.5698402910)
        switch vk { // büyük tuşlar: kalın, boğuk ve uzun
        case 0x20: pitch = 0.50; bright = 0.30; decay = 0.110 // boşluk
        case 0x0D: pitch = 0.60; bright = 0.65; decay = 0.095 // enter
        case 0x08: pitch = 0.68; bright = 1.10; decay = 0.080 // silme
        case 0x10: pitch = 0.64; bright = 0.35; decay = 0.070 // shift
        case 0x14: pitch = 0.74; bright = 0.50; decay = 0.065 // caps lock
        case 0x09: pitch = 0.78; bright = 0.90; decay = 0.060 // tab
        default: break
        }

        // Switch karakteri: vuruşun rengi, klik (gecikmeli vuruşun önünde) ve genel güç.
        var clickHz = 0.0, clickDecay = 0.0, body = 1.0, level = 0.9, cutoff = 1800.0
        switch sound {
        case .blue:
            clickHz = 4300 * pitch.squareRoot(); clickDecay = 0.0035
            body = 0.55; level = 0.85; pitch *= 1.12; decay *= 0.55
        case .green:
            clickHz = 2700 * pitch.squareRoot(); clickDecay = 0.006
            body = 0.8; level = 0.95; pitch *= 0.8; decay *= 0.8
        case .red:
            level = 0.6; pitch *= 0.75; bright *= 0.08; decay *= 0.6; cutoff = 800
        default: break
        }
        let delay = clickHz > 0 ? Int(0.007 * rate) : 0
        if release { body = 0; level *= 0.4; clickHz *= 1.15 }

        let last = src.count / 2 - 1
        let n = Int(Double(last) / pitch) + delay
        let a = 1 - exp(-2 * Double.pi * cutoff / rate)
        var out = [Float](repeating: 0, count: n * 2)
        var peak: Float = 0
        for c in 0..<2 {
            var low = 0.0
            for i in 0..<n {
                let since = max(0, i - delay)
                var x = 0.0
                if i >= delay {
                    let pos = Double(since) * pitch
                    let p = min(Int(pos), last - 1)
                    let f = pos - Double(p)
                    x = Double(src[2 * p + c]) * (1 - f) + Double(src[2 * p + 2 + c]) * f
                }
                low += a * (x - low)
                let fade = min(1, Double(n - 1 - i) / 480)
                let envelope = exp(-Double(since) / (decay * rate)) * fade
                let y = Float((low + bright * (x - low)) * envelope)
                out[2 * i + c] = y
                peak = max(peak, abs(y))
            }
        }

        if clickHz > 0 && peak > 0 {
            var newPeak: Float = 0
            for i in 0..<n {
                let t = Double(i) / rate
                let w = 2 * Double.pi * clickHz * t
                let wave = 0.6 * sin(w) + 0.35 * sin(w * 1.63) + 0.2 * sin(w * 2.41)
                let click = Float(wave * exp(-t / clickDecay))
                for c in 0..<2 {
                    let y = out[2 * i + c] / peak * Float(body) + click
                    out[2 * i + c] = y
                    newPeak = max(newPeak, abs(y))
                }
            }
            peak = newPeak
        }
        if peak > 0 {
            let gain = Float(level) / peak
            for i in 0..<out.count { out[i] *= gain }
        }
        return out
    }

    // MARK: Daktilo

    static func typewriter(vk: Int) -> [Float] {
        let hit = Clip.hit
        switch vk {
        case 0x0D:
            return carriage()
        case 0x20: // boşluk: şaryo bir diş ilerler
            let c = Clip(0.2, seed: 1)
            c.ring(0, 150, 0.03, 1)
            c.noise(0, 0.03, 900, 500, 1, 0.8, hit)
            c.noise(0.035, 0.012, 3500, 2500, 2, 0.7, hit)
            c.ring(0.035, 2300, 0.008, 0.3)
            return c.done(0.65)
        case 0x08:
            let c = Clip(0.2, seed: 2)
            c.ring(0, 210, 0.025, 0.7)
            c.noise(0, 0.02, 2200, 1200, 1.2, 0.8, hit)
            c.noise(0.05, 0.014, 3000, 2000, 2, 0.9, hit)
            c.ring(0.05, 1500, 0.012, 0.4)
            return c.done(0.7)
        case 0x10, 0x14: // shift: sepet kalkar
            let c = Clip(0.22, seed: 3)
            c.ring(0, 110, 0.04, 1)
            c.ring(0.004, 620, 0.02, 0.4)
            c.noise(0, 0.05, 700, 400, 0.8, 0.9, hit)
            c.ring(0.01, 1750, 0.03, 0.15)
            return c.done(0.6)
        default:
            break
        }
        // Kol hareketi, ardından harfin silindire çarpması, sonra kolun geri düşmesi.
        let p = 0.94 + 0.12 * spread(vk, 0.6180339887)
        let pan = (spread(vk, 0.7548776662) - 0.5) * 0.3
        let c = Clip(0.22, seed: vk)
        c.noise(0, 0.008, 2500, 3500, 1, 0.25, hit, pan: pan)
        c.noise(0.009, 0.022, 4200 * p, 1800 * p, 0.8, 1.5, hit, pan: pan)
        c.ring(0.009, 185 * p, 0.022, 0.9, pan: pan)
        c.ring(0.009, 1240 * p, 0.012, 0.5, pan: pan)
        c.ring(0.009, 2870 * p, 0.016, 0.35, pan: pan)
        c.ring(0.009, 4630 * p, 0.010, 0.25, pan: pan)
        c.noise(0.07, 0.012, 2600 * p, 1600 * p, 1.5, 0.3, hit, pan: pan)
        c.ring(0.07, 830 * p, 0.012, 0.12, pan: pan)
        return c.done(0.85)
    }

    // "Ding", şaryonun mandalları sayarak geri kayması ve sonda durması.
    private static func carriage() -> [Float] {
        let hit = Clip.hit
        let c = Clip(2.0, seed: 13)
        c.ring(0, 2093, 0.42, 0.9)
        c.ring(0, 2101, 0.36, 0.4)
        c.ring(0, 5650, 0.14, 0.3)
        c.ring(0, 8900, 0.05, 0.15)
        c.noise(0, 0.004, 5000, 5000, 1, 0.5, hit)
        c.noise(0.24, 0.5, 1100, 1900, 0.9, 0.22, Clip.swell)
        var t = 0.24
        var i = 0
        while t < 0.73 {
            let u = (t - 0.24) / 0.5
            let pan = -0.35 + 0.7 * u
            c.noise(t, 0.006, 3600 + Double(i % 3) * 300, 2600, 2, 0.5, hit, pan: pan)
            c.ring(t, 1900 + Double(i % 2) * 160, 0.005, 0.2, pan: pan)
            t += 0.024 - 0.010 * sin(Double.pi * min(1, u))
            i += 1
        }
        c.ring(0.75, 120, 0.05, 1, pan: 0.3)
        c.ring(0.75, 540, 0.025, 0.5, pan: 0.3)
        c.noise(0.75, 0.035, 2400, 900, 0.8, 1.2, hit, pan: 0.3)
        return c.done(0.85)
    }

    // MARK: Melodik: kanun benzeri tel; dizi (Hicaz) 53 komaya göre yazılıdır

    private static let scale = [0, 5, 17, 22, 31, 39, 44]
    static let chord = 100

    // Tuşun klavyedeki yeri → dizinin kaçıncı perdesi. Sağa ve yukarı gittikçe tizleşir.
    static func degree(vk: Int, scan: Int) -> Int {
        switch vk {
        case 0x0D: return chord             // enter: cümle karara bağlanır
        case 0x20: return -7                // boşluk: pes karar sesi
        case 0x08: return -1                // silme: yeden
        case 0x10, 0x11, 0x12: return -3    // shift, control, option: pes güçlü
        default: break
        }
        switch scan {
        case 0x02...0x0D: return 7 + scan - 0x02
        case 0x10...0x1B: return 4 + scan - 0x10
        case 0x1E...0x28: return 2 + scan - 0x1E
        case 0x2C...0x35: return scan - 0x2C
        default: return scan * 5 % 7
        }
    }

    private static func frequency(_ degree: Int) -> Double {
        let octave = Int((Double(degree) / 7).rounded(.down))
        let commas = Double(scale[degree - 7 * octave])
        return 220 * pow(2, Double(octave) + commas / 53)
    }

    static func note(degree: Int) -> [Float] {
        let c = Clip(1.9, seed: degree + 50)
        if degree == chord {
            for (i, d) in [-7, 0, 4, 7].enumerated() {
                string(c, 0.045 * Double(i), frequency(d), 0.8)
            }
            return c.done(0.75)
        }
        string(c, 0, frequency(degree), 1)
        return c.done(degree < 0 ? 0.6 : 0.55)
    }

    // Kanunda her perde üç telle çalınır; teller kıl payı farklı akortludur.
    private static func string(_ c: Clip, _ at: Double, _ hz: Double, _ amp: Double) {
        let length = min(1.8, 1.9 - at) * min(1, pow(440 / hz, 0.35))
        c.pluck(at, hz, length, amp, pan: 0)
        c.pluck(at + 0.001, hz * 1.0009, length, amp * 0.7, pan: -0.5)
        c.pluck(at + 0.002, hz * 0.9992, length, amp * 0.7, pan: 0.5)
        c.noise(at, 0.006, 3500, 2500, 1, amp * 0.12, Clip.hit)
    }

    // MARK: Hacker

    static func hacker(vk: Int) -> [Float] {
        let hit = Clip.hit, hold = Clip.hold
        switch vk {
        case 0x0D: // komut kabul edildi
            let c = Clip(0.5, seed: 4)
            c.tone(0, 0.06, 660, 660, 0.5, 5, odd: true, hold)
            c.tone(0.065, 0.06, 990, 990, 0.5, 5, odd: true, hold)
            c.tone(0.13, 0.2, 1320, 1320, 0.5, 5, odd: true, hit)
            c.tone(0.13, 0.35, 110, 45, 1, 1, odd: false, hit)
            return c.done(0.6)
        case 0x08: // veri silindi
            let c = Clip(0.14, seed: 5)
            c.tone(0, 0.1, 1500, 280, 0.6, 7, odd: true, hold)
            c.noise(0, 0.1, 5000, 1200, 2, 0.3, hit)
            return c.done(0.45)
        case 0x20:
            let c = Clip(0.16, seed: 6)
            c.tone(0, 0.12, 160, 70, 1, 3, odd: false, hit)
            c.noise(0, 0.005, 6000, 6000, 1, 0.5, hit)
            return c.done(0.6)
        case 0x1B: // erişim reddedildi
            let c = Clip(0.34, seed: 7)
            c.tone(0, 0.12, 196, 196, 0.7, 11, odd: true, hold)
            c.tone(0.15, 0.17, 147, 147, 0.7, 11, odd: true, hold)
            return c.done(0.5)
        default:
            break
        }
        let scale: [Double] = [1, 1.189207, 1.334840, 1.498307, 1.781797]
        let step = Int(spread(vk, 0.6180339887) * 10)
        let hz = 784 * scale[step % 5] * (step >= 5 ? 2 : 1)
        let pan = (spread(vk, 0.5698402910) - 0.5) * 0.5
        let c = Clip(0.13, seed: vk)
        c.noise(0, 0.003, 7500, 7500, 1, 0.7, hit, pan: pan)
        c.tone(0, 0.03, 190, 80, 0.5, 1, odd: false, hit, pan: pan)
        switch vk % 3 {
        case 0:
            c.tone(0.003, 0.05, hz, hz, 0.45, 5, odd: true, hit, pan: pan)
        case 1:
            c.tone(0.003, 0.022, hz, hz, 0.4, 5, odd: true, hold, pan: pan)
            c.tone(0.036, 0.03, hz * 1.5, hz * 1.5, 0.35, 3, odd: true, hit, pan: pan)
        default:
            c.tone(0.003, 0.055, hz * 1.6, hz * 0.8, 0.45, 3, odd: true, hit, pan: pan)
        }
        return c.done(0.45)
    }

    // MARK: Masaüstü Ses Efektleri

    static func render(_ effect: Effect) -> [Float] {
        let hit = Clip.hit, hold = Clip.hold, swell = Clip.swell
        switch effect {
        case .copy: // tarayıcı ışığı gidip gelir
            let c = Clip(1.15, seed: 21)
            c.noise(0, 0.01, 2500, 1800, 1, 0.8, hit)
            c.ring(0, 300, 0.015, 0.5)
            c.tone(0.05, 1.0, 100, 100, 0.09, 8, odd: false, hold)
            c.tone(0.08, 0.6, 420, 760, 0.2, 4, odd: false, hold, pan: -0.2)
            c.noise(0.08, 0.6, 1300, 2600, 1.2, 0.35, swell, pan: -0.2)
            c.noise(0.69, 0.02, 900, 600, 1, 0.5, hit)
            c.tone(0.71, 0.33, 980, 620, 0.18, 4, odd: false, hold, pan: 0.2)
            c.noise(0.71, 0.33, 2800, 1500, 1.2, 0.28, swell, pan: 0.2)
            c.ring(1.05, 170, 0.02, 0.5)
            c.noise(1.05, 0.02, 1500, 900, 1, 0.4, hit)
            return c.done(0.65)
        case .paste: // kâğıt merdanelerden çıkıp tepsiye düşer
            let c = Clip(0.95, seed: 22)
            c.tone(0, 0.6, 130, 130, 0.09, 8, odd: false, hold)
            c.noise(0, 0.02, 1200, 800, 1, 0.8, hit)
            for t in stride(from: 0.04, to: 0.55, by: 0.03) {
                c.noise(t, 0.012, 2300, 1700, 1.5, 0.3, hit, pan: 0.15)
            }
            c.noise(0.06, 0.5, 2600, 5200, 0.8, 0.55, swell)
            c.noise(0.6, 0.12, 3200, 900, 0.7, 0.9, hit, pan: 0.2)
            c.ring(0.61, 130, 0.03, 0.5)
            c.noise(0.7, 0.1, 4500, 2500, 1, 0.18, hit, pan: 0.2)
            return c.done(0.65)
        case .undo: // kaset geri sarar: tuş, hızlanan cıvıltı, duruş
            let c = Clip(0.95, seed: 23)
            c.ring(0, 240, 0.02, 0.9)
            c.noise(0, 0.015, 2600, 1400, 1, 1, hit)
            c.noise(0.05, 0.72, 2200, 4200, 2, 0.16, hold)
            c.tone(0.05, 0.72, 160, 310, 0.12, 6, odd: false, hold)
            var r = SeededRandom(5)
            var t = 0.06
            while t < 0.75 {
                let d = 0.018 + r.unit() * 0.03
                let u = (t - 0.06) / 0.7
                let from = (900 + 1500 * u) * (0.7 + 0.8 * r.unit())
                let to = from * (0.7 + 0.8 * r.unit())
                c.tone(t, d, from, to, 0.32, 3, odd: false, swell, pan: r.unit() * 0.6 - 0.3)
                t += d * (0.8 + 0.5 * r.unit())
            }
            c.ring(0.79, 170, 0.03, 1)
            c.ring(0.79, 900, 0.012, 0.4)
            c.noise(0.79, 0.02, 2200, 900, 1, 1, hit)
            return c.done(0.65)
        case .save: // ıstampaya hafif, kâğıda sert vuruş
            let c = Clip(0.6, seed: 24)
            c.ring(0, 190, 0.018, 0.3)
            c.noise(0, 0.03, 900, 500, 0.8, 0.3, hit)
            c.ring(0.17, 78, 0.07, 1.3)
            c.ring(0.17, 165, 0.04, 0.8)
            c.ring(0.17, 410, 0.018, 0.5)
            c.ring(0.17, 930, 0.010, 0.3)
            c.noise(0.17, 0.05, 1900, 500, 0.7, 1.4, hit)
            c.noise(0.36, 0.05, 2600, 3600, 1.5, 0.08, swell)
            return c.done(0.95)
        case .erase: // üç kısa silgi sürtmesi
            let c = Clip(0.3, seed: 25)
            for i in 0..<3 {
                let at = Double(i) * 0.085
                let forward = i % 2 == 0
                c.noise(at, 0.085, forward ? 1500 : 2500, forward ? 2500 : 1500, 1.4, 1 - Double(i) * 0.2, swell, pan: forward ? -0.2 : 0.2)
                c.noise(at, 0.085, 420, 420, 1.2, 0.35, swell)
            }
            return c.done(0.4)
        case .shred: // motor, bıçak dişleri ve çıtırtı
            let c = Clip(1.8, seed: 26)
            let rise: Envelope = { $0 }
            let steady: Envelope = { _ in 1 }
            let fall: Envelope = { 1 - $0 }
            let teeth: Envelope = { u in
                let bite = 0.55 + 0.45 * sin(2 * Double.pi * 46 * 1.15 * u)
                return Clip.hold(u) * bite
            }
            c.tone(0, 0.25, 40, 92, 0.2, 10, odd: false, rise)
            c.tone(0.25, 1.15, 92, 88, 0.2, 10, odd: false, steady)
            c.tone(1.4, 0.35, 88, 30, 0.2, 10, odd: false, fall)
            c.noise(0.2, 1.15, 2400, 3000, 0.7, 0.55, teeth)
            var g = SeededRandom(6)
            var t = 0.22
            while t < 1.33 {
                let hz = 2500 + 4000 * g.unit()
                let amp = 0.5 + 0.6 * g.unit()
                c.noise(t, 0.005, hz, 2500, 2, amp, hit, pan: g.unit() - 0.5)
                t += 0.004 + g.unit() * 0.014
            }
            return c.done(0.7)
        case .door: // gövde, pervaz, kilit dili ve odanın yankısı
            let c = Clip(1.3, seed: 27)
            c.noise(0, 0.07, 500, 900, 0.8, 0.12, swell)
            c.ring(0.07, 62, 0.13, 1.5)
            c.ring(0.07, 104, 0.08, 1)
            c.ring(0.07, 235, 0.04, 0.6)
            c.ring(0.07, 520, 0.02, 0.35)
            c.noise(0.07, 0.09, 1400, 250, 0.6, 2.2, hit)
            c.noise(0.115, 0.012, 3200, 2200, 2, 0.7, hit, pan: 0.2)
            c.ring(0.115, 1850, 0.015, 0.25, pan: 0.2)
            c.noise(0.15, 0.03, 700, 500, 1.5, 0.4, hit, pan: 0.1)
            c.noise(0.08, 1.1, 650, 180, 0.6, 0.45, hit, pan: -0.3)
            c.noise(0.09, 1.1, 500, 150, 0.6, 0.45, hit, pan: 0.3)
            return c.done(0.95)
        }
    }
}
