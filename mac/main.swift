// Tuş Sesi (Mac): her tuş basışında ses çalan menü çubuğu programı.
// Ne yazıldığı kaydedilmez ve hiçbir yere gönderilmez; yalnızca kaç kez basıldığı sayılır (bkz. Istatistik.swift).
import AppKit

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
