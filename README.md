# Tuş Sesi

Her tuşa bastığında ses çalan küçük bir program. Sıradan klavyeni mekanik klavye, daktilo ya da telli bir çalgı gibi duyurur.

![Tuş Sesi paneli, Hacker görünümü ve Masaüstü LCD](gorsel/tus-sesi.png)

<sub>Görüntülerdeki tuş sayıları örnektir.</sub>

## Özellikler

- **Yedi ses:** Punch, Blue, Red, Green, Daktilo, Melodik ve Hacker. Her tuşun sesi biraz farklıdır; boşluk, Enter ve silme tuşları belirgin biçimde ayrılır.
- **Melodik:** Yazdıkça telli bir çalgı sesi çıkar, Enter cümleyi karara bağlar.
- **Hacker:** Sesle birlikte panel de yeşil-mor bir terminale dönüşür.
- **Masaüstü Ses Efektleri:** Kopyalayınca tarayıcı, yapıştırınca kâğıt, geri alınca kaset, kaydedince damga sesi gelir. Her şeyi seçip silersen kâğıt öğütücü çalışır, pencere kapanınca kapı çarpar.
- **Masaüstü LCD:** Ses dalgasını gösteren, hep üstte kalan küçük ekran. Sürükleyerek taşınır.
- **Haftalık özet:** Kaç tuşa bastığını, en yoğun gününü ve saatini gösteren kart. Pazartesi günleri sıfırlanır.

## Gizlilik

Program tuşları ses çalmak için dinler. **Ne yazdığın kaydedilmez ve hiçbir yere gönderilmez**; programın internet bağlantısı kuran bir kodu yoktur. Yalnızca sayılar tutulur (güne ve saate göre basış, silme, kopyalama, geri alma ve kaydetme sayısı) ve bunlar kendi bilgisayarında kalır. İlgili kod: [Istatistik.cs](Istatistik.cs) ve [mac/Istatistik.swift](mac/Istatistik.swift).

## Windows

64 bit Windows ve .NET Framework 4 gerekir. Windows 10 ve 11'de .NET Framework 4 hazır gelir. Program Windows 11'de denendi.

**Hazır indir:** [Releases](../../releases/latest) sayfasından `TusSesi.exe` dosyasını al ve aç. Simgesi saatin yanında belirir, tıklayınca panel açılır. Program imzalı olmadığı için Windows uyarı gösterebilir.

**Kendin derle:** Ek bir program kurman gerekmez; derleyici Windows'un içindedir.

1. Bu sayfadaki **Code > Download ZIP** ile dosyaları indir ve klasöre çıkar.
2. Klasörde PowerShell açıp şunu çalıştır:

   ```powershell
   powershell -ExecutionPolicy Bypass -File derle.ps1
   ```

3. Oluşan `TusSesi.exe` dosyasını aç.

## Mac (denenmedi)

macOS 11 ve üzeri için yazıldı, ancak **henüz gerçek bir Mac'te denenmedi**. Denersen sonucu Issues bölümünden bildirmen çok işe yarar.

**Hazır indir:** [Releases](../../releases/latest) sayfasından `TusSesi-mac.zip` dosyasını al, içindeki programı Uygulamalar klasörüne taşı ve aç. İmzalı olmadığı için Mac ilk açılışta engeller; Sistem Ayarları > Gizlilik ve Güvenlik bölümünden **Yine de Aç** de.

**Kendin derle:** Terminal'e `bash ` yaz, `mac/derle.command` dosyasını pencereye sürükle ve Enter'a bas. Program tuşları duyabilmek için Giriş İzleme izni ister. Ayrıntılar: [mac/OKU.txt](mac/OKU.txt).

## Klasörler

| Yer | İçerik |
| --- | --- |
| `*.cs`, `derle.ps1` | Windows sürümü |
| `mac/` | Mac sürümü |
| `.github/workflows/` | Her yüklemede iki sürümü de derleyen GitHub Actions ayarı |
| `simge/` | Simge görseli ve ondan simge dosyalarını üreten betik |
| `click.f32` | Punch, Blue, Red ve Green seslerinin türetildiği kısa kayıt |

Daktilo, Melodik, Hacker ve masaüstü efektleri kayıt kullanmaz, kodla üretilir.

## Lisans

[MIT](LICENSE)

---

@engerekliyim
