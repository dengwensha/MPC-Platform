# CNC SimPro — V8 postprocessor katmanı
27 Kasım 2026

ZIP'i tamamen aynı klasöre çıkarın; index.html dosyasını açın. engine.js dosyasını HTML ile birlikte tutun. Referans: reference/cnc-simpro-v7.html (değiştirilmemiş).

Motor algoritması ve pencereye açılan CNCEngine API'si değiştirilmeden engine.js dosyasına taşındı. Bu klasik bir script dosyasıdır; ES module veya CommonJS export dönüşümü henüz yapılmadı. Motor DOM kullanmaz, fakat window üzerinden dışa açılır.

## Çalıştırılan kontroller
Node.js ile:
- node tests/run.cjs : 52/52 PASS. Motor bloğu referansla metin olarak aynı; her test çağrısında iki motorun tam JSON sonucu karşılaştırılır.
- node tests/ui-smoke.cjs : 8/8 PASS. Taklit DOM/canvas ile gerçek UI scripti ve engine.js yüklenir.
- node tests/fanuc-post.cjs : 15/15 PASS. Fanuc 0i-MF postprocessor.
- node tests/heidenhain-post.cjs : 18/18 PASS. Heidenhain TNC 640 ISO postprocessor.
- node tests/siemens-post.cjs : 18/18 PASS. Siemens SINUMERIK 840D sl postprocessor.
- node tests/mitsubishi-post.cjs : 19/19 PASS. Mitsubishi M80 postprocessor.

## UI düzeltmeleri
Referansta UI retractZMm göndermiyordu. Açık retractZ alanı eklendi; 50 mm yalnız düzenlenebilir örnek değerdir, güvenli açıklık garantisi değildir.
Örneğin başlangıcı 50 mm yapıldı, ilk rapid bitişi sonraki hareketle uyumlu 0 mm yapıldı. Bu örnek işleme stratejisi veya çarpışma güvenliği kanıtı değildir.
Form sayılarındaki || varsayılanları kaldırıldı: boş/0 değerleri motor kontrolünden kaçıramaz.

## Çizim düzeltmesi
Her çizgi artık önceki hareketin başlangıcı yerine kendi fromMm → toMm uçlarını kullanır. İlk hareket de çizilir; koordinatsız komutlar atlanır. Üst görünümde dört eksene paralel kesme kenarı testi eklendi: taklit canvas ile 8/8 UI testi geçti. Gerçek tarayıcıda yeniden kontrol bekleniyor.

## Koşullu geri çekilme (V7)
Son konumlu hareketin Z değeri retractZMm ile tam olarak eşleşiyorsa geri çekilme hareketi eklenmez. Farklıysa RapidMove olarak eklenir ve tam doğrulamadan (profil, sınır, yuvarlama) geçirilir. Kullanıcı hareketleri hiçbir durumda silinmez veya değiştirilmez. Bu davranış 5 kabul senaryosuyla doğrulandı:
- Son Z=50, retractZMm=50 → geri çekilme eklenmez
- Son Z=0, retractZMm=50 → Z50 geri çekilmesi eklenir
- Son Z=50, retractZMm=60 → Z60 geri çekilmesi eklenir
- Konumlu hareket yok, startPositionMm.z=50, retractZMm=50 → geri çekilme eklenmez
- Sınır dışı retractZMm → üretim engellenir (ok:false)

**Bu kabul yazılım örneğiyle sınırlıdır; tezgâhta çalıştırma onayı değildir.**

## Postprocessor katmanı (V8)
Motor (engine.js) taşıma-agnostik typed move listesi üretir. Her kontrolör için ayrı postprocessor bu listeyi kontrolöre özgü NC metnine çevirir.

API: `postprocess(moves, profile, options) → { ncText, lineMap }`
- `lineMap`: her NC satır numarası → kaynak `move.id` eşlemesi.

| Dosya | Kontrolör | Başlık | Birim | Mil | Bitiş |
|---|---|---|---|---|---|
| fanuc-post.js | Fanuc 0i-MF | % / Oxxxx | G21 | M03 Sxxx | M30 / % |
| heidenhain-post.js | Heidenhain TNC 640 ISO | % / BEGIN PGM | — (BEGIN satırında) | M3 Sxxx | END PGM |
| siemens-post.js | Siemens 840D sl | %_N_AD_MPF | G71 | M3 S=xxx | M30 |
| mitsubishi-post.js | Mitsubishi M80 | % / Oad | G21 | M03 Sxxx | M02 / % |

Ortak özellikler: modal G/F baskısı, WCS seçimi (G54–G59), satır no artışı, koordinat/ilerleme hassasiyeti profile'dan.

## Sınırlar
Çalışan Chromium yürütülebiliri bulunamadığından gerçek tarayıcı testi tamamlanmadı. tests/browser.cjs bunun için hazırlanmıştır (Playwright ve çalışan Chrome gerekir; CHROME_PATH ile konum belirtilebilir).
Motorun 52 testten geçmesi gerçek CNC/kontrolör uygunluğu veya tüm olası girdilerin doğrulandığı anlamına gelmez. Çarpışma kontrolü yapılmaz. Gerçek kontrolör profili, WCS/ofsetler, bağımsız NC geri okuma ve fiziksel kabul ayrıca gereklidir.

## Sonraki elle kontrol
index.html açılır, örnek BAŞARILI görünür; çizim, oynatma ve NC indirme denenir. retractZ boş, takım çapı 0 ve INCH seçiminde HATA beklenir. Dosya yerleşimi korunmalıdır.
