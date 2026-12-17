# MPC SR02 — B6 ile ilgili bölümler (§40–§45, §50–§52)

Kaynak: MPC SR02 Claude Doc (rev 55), 17 Aralık 2026 dışa aktarımı. Metin değiştirilmeden alınmıştır. §46–§49 CNC incelemeleridir (PR #149/#150) ve B6 içermez; bu yüzden bu dosyaya alınmadı.

## §40 — PR #142: B6 yakalama maliyeti ölçümü (e3e8df5)

**Kapsam.** f55bbb6 → e3e8df5 (bfc6d63 araç, 45f6f7a Linux kanıtı, e3e8df5 Windows kanıtı). 192 dosya: `src/` ve `tests/` altında **sıfır** değişiklik. Eklenenler: `tools/ci/B6CaptureProbe` (yansımayla gerçek `CaptureFromFile` ve `TargetProducer.Read` çağıran ayrı BCL araç), CI adımı (264b16e tabanı pinli ikinci checkout), protokol/sonuç belgeleri ve kanıt JSON'ları.

### Doğrulanmış

- Retained kanıt hash'leri: Linux 125, Windows 59 giriş; uyumsuzluk 0.
- R03 sayılarını ham ölçüm kayıtlarından yeniden hesapladım; belge tablolarıyla birebir. Windows #301: taban sıcak medyan 0,702 s → güncel 4,873 s; izole hedef 4,259 s; ilk çağrı en çok 6,100 s; tepe 505,4 MiB; sıcak tahsis 514 → 1935 MiB (hedef tek başına 1421 MiB). Linux: 0,766 → 5,426 s, tepe 461,5 MiB.
- Tüm tekrar semantiği, taban/güncel ortak kanıt, sahipli/nötr hedef verisi eşit; bırakılan tüm nesneler toplandı.
- Zamanlayıcı dışı (bağlama, ön hash, projeksiyon, JSON) ve içi (üretimin kendi A1 precheck'i) doğru ayrılmış. Nötr hedef sonucu C1 kapısına verilmiyor; aracın Application'a seam/friend eklemediği doğru.
- `CaptureFromFile` için `src/` altında üretim çağıranı yok: \~7× maliyet şu an Worker içe aktarma yolunu etkilemiyor, gizli bir maliyet. İlk tüketiciyle birlikte gerçekleşir.

### Risk

- **R1 — Bellek payı yok:** Windows R03 tepe 505–507 MiB; 512 MiB hedefinin altında \~%1 pay. Ayrıca ölçülen tepe araç sürecinin ömür boyu tepesi; gerçek Worker sürecindeki tepe farklı (daha yüksek de olabilir) — hedef bu koşulda karşılanmış sayılamaz.
- **R2 — 5 s etkileşimli hedef zaten aşılıyor:** Windows R03 sıcak hedef 4,26 s (#301) ve kullanıcının bildirdiği #302'de sıcak yakalama 6,14 s, ilk çağrı 7,32 s (10 s tavanın %73'ü). Belgedeki “sıradan kabul edilen dosyalar için en çok 5 s” ifadesi Linux örneklerine dayanıyor; Windows'ta R03 için doğru değil.
- **R3 — CI zaman gürültüsü:** #301 → #302 arasında aynı kodla R03 sıcak süre \~%26 değişti. CI süreleri bütçe kabulü için kullanılamaz (PR'ın eşik koymaması doğru).
- **R4 — Tahsis baskısı:** yakalama başına \~1,9 GiB geçici tahsis (tabanın 3,8 katı); tutulan heap küçük (\~63 MiB). Sorun sızıntı değil, hedef aşamasının iş/tahsis hacmi.

### Öneri

- **Ö1:** Belgedeki Windows tablosu #301'e (45f6f7a) dayanıyor; son head #302 (e3e8df5) sayıları (6,14 s / 7,32 s / 507 MiB) PR açıklamasına veya sonuç belgesine eklensin; iki koşu arasındaki fark açıkça yazılsın.
- **Ö2:** “En çok 5 s” satırı “Windows R03'te karşılanmıyor” diye düzeltilsin.
- **Ö3:** 512 MiB yükseltilmesin. İlk tüketiciden önce: (a) TargetProducer iş/tahsis iyileştirmesi ayrı PR'da (taban: 1421 MiB tahsis); (b) ölçüm gerçek Worker sürecinde ve sahibin 16 GB makinesinde özel korpusla; (c) kabul ölçütü: R03 tepesi ≤ \~410 MiB (en az %20 pay) veya sahibin gerekçeli, açık bir üst sınır kararı; (d) zorlama Windows'ta süreç dışı (ör. Job Object bellek/süre sınırı, aşımda başarı üretmeyen hata) olarak tasarlansın; çağrı sonrası kronometre yeterli değil.

### Kararlar

1. Gerçek yakalama ile hedef denetiminin ayrı ölçülmesi, belgelenen sınırlarla — **Evet, yeterli.**
2. Linux 20 + Windows 9 dosya kanıtı sonuçların değişmediğini ve nesnelerin bırakıldığını göstermeye — **Evet, yeterli** (en kötü durum veya özel Windows kabulü için değil).
3. Bütçe — **Tek eşzamanlı yakalama: uygun. 10 s tavan: öneri olarak uygun. 512 MiB: hedef olarak uygun, ancak bugünkü kodla Windows'ta karşılanmış sayılmaz.** Dar pay yükseltmeyle değil, Ö3 ile ele alınsın; 5 s etkileşimli hedef de R03 için yeniden değerlendirilsin.
4. **Evet — yeşil son-head Windows CI ile merge edilebilir.** Özel Windows korpusu, bütçe kabulü, zorlama tasarımı ve iyileştirme #141'de açık kalır; #141 bu PR ile kapanmaz.

**Sonuç:** PR #142 kabul (yalnız ölçüm). İlk tüketici, Ö3 koşulları sağlanana kadar bloke. M2 açık.

**§40 eki (GitHub API ile doğrulandı):** CI #302 (run 45438469437), head `e3e8df5`, `validate` işi başarılı. Log'dan: 94 + 1366 + 91 + 526 + 171 = **2248/2248** test, kaynak-yüz Worker kabulü **5/5**, B6 adımı başarılı. #302'nin R03 süre/bellek sayıları yalnız artifact içinde (log'da yok); artifact indirme adresi bu oturumun ağ izinlerince engellendiği için 6,14 s / 7,32 s / 507 MiB değerleri sahip beyanı olarak kalıyor. §40 kararları değişmedi: #142 merge edilebilir.

## §41 — PR #143: Hedef doğrulama tahsis iyileştirmesi (2ba8254)

**Kapsam.** Base 927bed5 (#142 merge) → 139efdf (kod) → 2ba8254 (kanıt/araç/workflow). Üretim değişikliği yalnız `TargetProducer.cs`; test değişikliği yalnız kaynak hash pini. 139efdf → 2ba8254 arasında `src/` ve `tests/` değişmedi. CI #305 ve kanıtlar GitHub API ve depo üzerinden doğrulandı.

### Doğrulanmış

- **Statik meta veri yalnız sözleşmeden:** `Profiles` ve `Fields` hash-pinli gömülü sözleşmeden kuruluyor; kaynak dosya, oturum veya gözlem statik alanda tutulmuyor. Sözleşmede yinelenen anahtar yok, yani `ToDictionary` eski `GetProperty` davranışıyla aynı sonucu veriyor.
- **Alan sırası:** `Fields` bileşen/alan sırası eski iç içe döngüyle aynı; yalnız bilinen imzalar için kullanılıyor (Unclassified satırlar önce atlanıyor).
- **ValueEquals eşdeğerliği:** sözleşmedeki 345 literal/kind/type\_name/ordering/admission/hedef imza değerinin tümü boş olmayan string; `RawText` ve `TypeName` null olmayan string. Bu koşullarda `ValueEquals` ile eski `GetString() ==` karşılaştırması aynı sonucu verir.
- **Döngü eşdeğerliği:** `Any`/`foreach` dönüşümleri aynı kısa devre ve sırayı koruyor (one\_of, Direction3, üye, hedef imza).
- **Referans listesi:** `ReadReferences` eski özyinelemeli `References` ile aynı tip sırasını, aynı bileşen sırasını ve çokluğu koruyor. Dizi per-capture `Check` satırında tutuluyor; `TargetData` satırları taşımıyor; yaşam döngüsü kontrolü tüm nesnelerin toplandığını gösteriyor.
- **C1/A1:** TargetBinding ve TargetObservation kaynak hash'leri değişmedi; doğrudan aynı-envanter precheck çağrısı, issuer'lar, revizyonlar, neden kodları ve sıralama dokunulmamış. Yeni pin (CB3F7DB6…DAA4) dosyayla eşleşiyor.
- **33 girdi:** `target-audit` altındaki 33 dosya, #140 run-1 anlık görüntüleriyle DLL hash'leri dışında birebir eşit; 20 TargetBoundOnly / 13 Blocked. Linux kanıt hash'leri: 159 giriş, uyumsuzluk 0.
- **Yeniden hesaplanan sayılar:** R03 Linux sıcak 5,310 → 3,624 s, tahsis 1935,6 → 1357,2 MiB, tepe 461,53 → 458,66 MiB; Windows #304 6,146 → 4,269 s, tepe 506,75 → 489,77 MiB. CORE BAS tepe 226,08 → 230,07 MiB; CORE STEEL 314,79 → 318,60 MiB. Hepsi PR beyanıyla aynı.
- **CI #305 (2ba8254):** başarılı. 2248/2248 test, Worker 5/5, kesin hedef denetim karşılaştırması 9 açık girdi + 13 kontrol PASS.

### Risk

- **R1 — Bellek kazancı yok:** #305'te R03 tepe 505,25 → 507,32 MiB arttı (#304'te azalmıştı). Tutarlı bir tepe düşüşü yok; 512 MiB altında pay hâlâ \~%1. §40 Ö3 koşulları (≤ \~410 MiB veya sahip kararı, gerçek Worker ölçümü, süreç dışı zorlama) açık.
- **R2 — 5 s hedefi:** ilk çağrı en çok Linux 5,283 s, Windows 5,538 s (#305'te 5,261 s); hâlâ 5 s'nin üzerinde.
- **R3 — Küçük tepe artışları:** CORE BAS/STEEL'de +\~4 MiB (%1–2). Sebebi per-row referans dizileri; geçici, sızıntı değil. Belgelenmiş.

### Öneri

- **Ö1:** Sonraki bellek PR'ında tepeyi belirleyen ana kalemler (envanter + hedef geçici yapıları) profil aracıyla ayrı ayrı ölçülsün; süreç ömür boyu tepesi bu ayrımı vermiyor.
- **Ö2:** Windows kanıt hash doğrulamasını bu incelemede yalnız PR beyanı ve CI log'u üzerinden kabul ettim; Linux kanıtını tek tek doğruladım.

### Kararlar

1. Sözleşme alanlarının önceden hazırlanması ve referansların yakalama içinde saklanması — **Evet, kuralları ve C1/A1 sınırını koruyor.**
2. İki turlu 20 dosya ölçümü ve 33 girdide karar/neden eşitliği — **Evet, bu iyileştirme iddiası için yeterli.**
3. **Evet — yalnız süre/tahsis iyileştirmesi olarak kabul.** Bellek bütçesi kapanışı veya pay kabulü değil.
4. **Evet — yeşil CI #305 ile #143 merge edilebilir.** Bellek bütçesi, 5 s hedefi, gerçek Worker/özel korpus ölçümü ve zorlama tasarımı #141'de ayrı takipte kalır.

**Sonuç:** PR #143 kabul. İlk tüketici bloke olmaya devam ediyor; #141 ve M2 açık.

## §42 — PR #144: Canlı heap profili (c53ba89)

**Kapsam.** 9b5f033 (#143 merge) → 2418d44 → c53ba89. `src/` ve `tests/` altında **sıfır** değişiklik. Eklenenler: `tools/ci/B6HeapProbe` (Program.cs, build\_diagnostic\_copy.py, run\_profile.py), bir CI adımı, profil belgesi ve Linux kanıtı. CI #308 ve kanıt GitHub API ve depo üzerinden incelendi.

### Doğrulanmış

- **Tanılama kopyası üretimden ayrı:** kopya `git archive 9b5f033` ile depo dışında kuruluyor; 10 ekleme tam-bir-kez çapa kontrolüyle yapılıyor. Eklemeler yalnız `AppDomain.GetData` üzerinden null olabilen bir gözlemci çağrısı; karar mantığına dokunmuyor.
- **Kaynak hash'leri tutarlı:** overlay'deki “Before” hash'leri onaylı pinlerle aynı (TargetProducer CB3F7DB6…, TargetBinding 2A44B81A…, InventoryEvidence 7D960E22…).
- **Mod ayırma:** probe, overlay işaret dosyası ile mod uyuşmazsa duruyor; kanonik veya envanter modunda kontrol noktası oluşursa hata veriyor. Tanılama çıktısı `ProfileIsEligibilityEvidence=false`, `ConsumerInvoked=false`.
- **Sonuç eşitliği:** Linux'ta 4 dosya × 2 tur için kanonik ve tanılama sonuç hash'leri eşit (karar, sıralı nedenler, şiddet, indeksler, ilişkili kimlikler, iç hata metni hash'i dahil). 26 anlık görüntü hash'i: uyumsuzluk 0.
- **Yeniden hesaplanan R03 değerleri** (iki turda aynı): giriş 76,8 → satırlar 283,7 → ters indeks 299,3 → A1 öncesi 299,4 → A1 sonrası 299,5 MiB. 135.828 satır, 135.777 indeks anahtarı. Ayrı envanter okuması 63,0 MiB; yakalama sonrası tutulan 64,9 MiB.
- **Oran tutarlı:** satır aşaması artışı envanterin yaklaşık 3 katı — R03 207/63, CORE STEEL 117/37, CORE BAS 78/25,6 MiB. Satır başına \~1,4–1,6 KB.
- **CI #308:** başarılı. 2248/2248, Worker 5/5, kesin hedef denetimi 9 + 13 PASS, gözlemci self-test PASS, profil 12 süreç + 3 negatif kontrol PASS. #307 düzeltmesi hash kontrolünü gevşetmiyor; Windows girdileri aynı turdaki B6 manifestine bağlanıyor.

### Risk

- **R1 — Tanılama kopyası sabit commit'e bağlı:** CI adımı kopyayı her zaman 9b5f033'ten kuruyor, kanonik ise HEAD derlemesi. Sonraki optimizasyon PR'ı TargetProducer'ı değiştirip aynı kararları üretirse eşitlik kontrolü geçer, ama profil eski kodu ölçmeye devam eder. Bu sessiz bir sapma olur.
- **R2 — Windows R03 sayıları:** log'da yok, artifact bu oturumun ağ izinlerince engelli. Windows değerlerinin Linux ile aynı olduğu sahip beyanıdır.
- **R3 — Kontrol noktası kapsamı:** satır aşaması tek aralık; Parts sözlükleri, yeniden ayrıştırılan parametre ağaçları ve #143 referans dizileri ayrışmıyor.

### Öneri

- **Ö1 (sonraki PR'dan önce):** `build_diagnostic_copy.py`, HEAD'deki üç dosyanın normalize hash'i overlay “Before” hash'leriyle eşleşmezse dursun; ya da kopyayı HEAD'den kursun ve sabit commit'i yalnız kayıt olarak tutsun.
- **Ö2 (tasarım girdisi):** satır aşaması her kayıt için `StepEvidenceSyntax.Components(record.RawStatement)` ile envanterin zaten tuttuğu veriyi yeniden ayrıştırıp satır ömrü boyunca saklıyor. Sonraki tasarım şunları karşılaştırmalı: (a) ayrıştırılmış ağacı yalnız alan/spline kontrolü süresince tutup satırda imza + rol + referans bırakmak; (b) A1 çağrısından önce satır ağaçlarını bırakmak (A1 aralığında \~82 MiB geçici tahsis 300 MiB canlı veriyle çakışıyor); (c) envanterin mevcut ayrıştırılmış temsilini kullanmak. Bunlar sonraki aşamalardaki erişim ihtiyacına bağlı olduğu için uygulamadan önce kısa bir tasarım notu gerekli.
- **Ö3:** satır aşamasını alt kalemlere bölen bir ek kontrol noktası (Parts vs. referans dizileri).

### Kararlar

1. Yöntem ve güven sınırı — **Evet, yeterli.** Üretimde C1/A1 sınırlarının değişmediği kabul edilebilir: `src/` aynı, eklemeler yalnız tek kullanımlık kopyada, sonuç eşitliği doğrulanmış. R1 sonraki PR'dan önce kapatılmalı.
2. Dar bulgu — **Evet, destekleniyor:** ayrıştırılmış hedef satırları envanterin \~3 katı geçici canlı veri oluşturuyor; ters indeks küçük, A1 kalıcı büyüme yaratmıyor. Kesin nesne grafiği veya doğal tepe iddiası değil.
3. Sonraki araştırma — **Evet, doğru öncelik.** Uygulamadan önce Ö2 seçeneklerini karşılaştıran kısa bir tasarım incelemesi ve Ö1 gerekli; ek ham kanıt gerekmiyor.
4. **Evet — yeşil CI #308 ile merge edilebilir.**

**Sonuç:** PR #144 kabul (yalnız ölçüm). Bellek bütçesi, gerçek Worker ölçümü ve ilk tüketici #141'de; M2 açık.

## §43 — PR #145: Kaynak koruması ve satır tutma tasarımı (0f08552)

**Kapsam.** 8068a39 (#144 merge) → 0f08552, tek commit. Değişenler: workflow, `build_diagnostic_copy.py`, yeni `test_diagnostic_copy.py` ve `B6-Row-Retention-Design.md`. `src/` ve `tests/` değişmedi. CI #310 GitHub API üzerinden incelendi.

### Doğrulanmış

- **Kaynak koruması:** sabit `9b5f033` checkout'u kaldırıldı; kopya `git archive HEAD` ile kuruluyor. Üç dosyanın normalize hash'i çalışma ağacı ile HEAD arasında karşılaştırılıyor. `src` ve derleme girdilerinde değişmiş, staged veya izlenmeyen dosya varsa işlem duruyor. Arşivden önce ve sonra aynı kontrol tekrarlanıyor; çıkarılan dosyalar da yeniden doğrulanıyor.
- **Regresyon testi:** geçici bir Git deposunda temiz durum kabul; dirty, staged, izlenmeyen ve başka src dosyası değişikliği ret; davranışı değiştirmeyen yeni commit'in hash'i profil kaynağında görünüyor. §42 R1'in tarif ettiği sessiz sapma tam olarak bu testle yakalanıyor.
- **CI #310:** başarılı. Log'da kaynak koruması PASS, 10 çapa eklemesi, profil 12 süreç + 3 negatif kontrol, Worker 5/5, kesin hedef denetimi 9 + 13 PASS.
- **C seçeneği sınırı doğru:** envanter kaydı ham metin, tür/bileşen adları ve referans kimlikleri tutuyor; ayrıştırılmış parametre ağacı tutmuyor. Yeniden kullanılacak hazır bir yapı yok.
- **Sonraki okumalar (kodda kontrol ettim):** Bind/A1 sonrasında ağaç okuyan yerler şunlar:
  - **tüm** ShapeRepresentation satırlarının kendi bileşeni (yalnız seçilen değil, üye arama hepsini tarıyor);
  - SRR, SDR, PDS, PD bileşenleri;
  - yerleştirme öğelerinde `AXIS2_PLACEMENT_3D` varlığı;
  - geometry/main satırlarının öğe listesi;
  - STYLED\_ITEM ve PRESENTATION\_LAYER\_ASSIGNMENT ağaçları;
  - köke gelen **her rolün** kaynağında `P(s,"STYLED_ITEM")` ve `P(s,"PRESENTATION_LAYER_ASSIGNMENT")`.

  Kapanış ve Kahn grafiği yalnız referans dizilerini kullanıyor. Tasarım tablosu bunların çoğunu kapsıyor.

### Risk

- **R1 — Rol yerine bileşen bazında bırakma gerekli:** son iki okuma rolüne bakılmaksızın kaynak satırın bileşenini sorguluyor. Rol bazında bırakılırsa nedenler sessizce değişir. Yerleştirme kontrolü de bileşen yokluğunu ret sayıyor; Parts tamamen boşaltılırsa varlık anlamı bozulur.
- **R2 — Kazanç belirsiz:** B, satır kurma tepesini değiştirmiyor; yalnız A1 ve sonrasındaki çakışmayı azaltır. R03'te gerçek tepe kurma anındaysa ölçülebilir kazanç çıkmayabilir.
- **R3 — Kayıtlı kaynak commit'i:** PR CI'ında `SourceCommit` sentetik merge commit'i oluyor; incelenen head ile denkliği elle kanıtlanmak zorunda kalıyor (nit).

### Öneri

- **Ö1 (B uygulaması için koşul):** bırakma, sonraki okumalardan türetilmiş açık bir **bileşen-adı izin listesine** göre yapılsın; rol listesine göre değil. Her satırda bileşen adları kümesi korunsun, böylece `P()` ve `ContainsKey` varlık anlamı değişmez. Yalnız izin listesi dışındaki bileşenlerin parametre ağaçları bırakılsın.
- **Ö2 (testler):** her sonraki okuma için en az bir negatif test olsun (yerleştirme yokluğu, styled/layer kaynaklı kök girişi, ikinci ShapeRepresentation üyeliği, bilinmeyen/kısmi satır). Bırakma sonrası erişilirse gürültülü hata veren bir debug iddiası (yalnız test derlemesinde) eklensin.
- **Ö3 (kabul eşiği):** B ancak ölçülebilir kazançla merge edilsin: tanılama profilinde A1 öncesi heap'te belirgin düşüş ve gerçek yakalamada süre/tahsis/tepe gerilemesi olmamalı. Kazanç yoksa kod eklenmesin; sonuç negatif bulgu olarak belgelensin ve A'ya geçilsin.
- **Ö4 (nit):** overlay, PR head SHA'sını da (`github.event.pull_request.head.sha`) kaydetsin.
- **Ö5:** tanılama çapaları B ile değişirse, çapa güncellemesi aynı PR'da ayrı olarak gösterilsin; bırakma noktasına yeni bir kontrol noktası eklensin.

### Kararlar

1. Güncel kaynak/hash koruması — **Evet, §42 R1'i kapatıyor.** Elle verilmiş eski DLL'yi önlemediği belgede doğru yazılmış; CI'da iki DLL aynı işte kaynaktan derlendiği için yeterli.
2. **Evet — B ilk dar kapsam olarak uygun.** A'nın ileri referans ve Occurrence sırası maliyeti, C'nin okuyucu/model sahipliği değişikliği daha büyük.
3. **Kısmen — Ö1–Ö3 eklenerek yeterli.** Korunacak veri listesi, 20 dosya + 13 kontrolde karar/neden eşitliği ve uygulama matrisi doğru temel. Bileşen bazında bırakma, okuma başına negatif test ve kazanç eşiği kabul koşullarına eklenmeli.
4. **Evet — yeşil CI #310 ile merge edilebilir.** Ardından B'nin ayrı uygulama PR'ına Ö1–Ö5 ile geçilebilir.

**Sonuç:** PR #145 kabul. İlk tüketici ve bellek bütçesi #141'de; M2 açık.

## §44 — PR #146: B negatif sonucu ve A tasarımı (7245e44)

**Kapsam.** f204c03 (#145 merge) → 159b50c (B denemesi) → 7245e44. Son `src/` başlangıçla birebir aynı (fark 0 satır). Kalanlar: 5 negatif test vakası (4 metot, biri 2 durumlu Theory), `B6_REVIEW_HEAD` kaydı, B negatif sonuç belgesi, A tasarım belgesi ve kanıt paketi. CI #313 GitHub API ile doğrulandı: başarılı.

### Doğrulanmış

- **B denemesi §43 Ö1'e uygun kurulmuştu:** sonraki okumalardan türetilmiş, rolden bağımsız bileşen izin listesi; anahtarlar korunuyor, yalnız izin dışı parametreler sözleşmeden türetilmiş boş, değişmez yer tutucularla değiştiriliyor. Envanter, referanslar, nedenler, A1 ve C1 dokunulmamış.
- **Negatif testler:** §43 Ö2'de istenen dört okumayı kapsıyor (yerleştirme yokluğu, sınıfsız styled/layer kök girişi, ikinci ShapeRepresentation, kısmi giriş). Mevcut kodda geçiyorlar ve gelecekteki her bırakma denemesi için koruyucu.
- **R03 sayıları (CaptureSummary'den):**
  - sıcak medyan 3836 → 3889 ms;
  - sıcak tahsis 1.423.134.000 → 1.423.134.168 bayt (+168);
  - tüm örneklerin süreç tepesi 480,00 → 479,78 MB;
  - sıcak maksimum 4999 → 4208 ms. Zaman gürültüsü medyan farkından büyük.

### Değerlendirme — §43 kabul eşiğinin düzeltilmesi

B'nin reddi doğru sonuç. Ama belirleyici neden **ilk çağrı tahsis artışı değil**: 39–64 KB, süreç başına bir kez oluşan statik yer tutucu tablosu. 1,4 GB'lık çağrı tahsisinin \~%0,004'ü. §43 Ö3'teki “gerileme olmamalı” ifadesini tolerans tanımlamadan yazdım; bu benim hatam. Belirleyici neden **gerçek süreç tepesinin düşmemesi**: kontrollü heap %43 düşerken tepe yerinde kaldı. Sonuç bellek hedefi açısından bir kazanç sağlamıyor.

**Önemli çıkarım:** tepe, A1 çakışmasında değil, satır kurma aşamasında (ve GC'nin o sırada ayırdığı segmentlerde) oluşuyor. Bu, A'yı tepe için tek anlamlı dar yol yapıyor.

### Kararlar

1. B'nin reddi ve geri alınması — **Evet, uygun.** Kayıt düzeltmesi: red gerekçesi “süreç tepesinde kazanç yok” olarak okunmalı. Bir kerelik başlatma tahsisi tek başına red nedeni sayılmamalı; aşağıdaki toleranslar bundan sonra geçerli.
2. **Evet — yeşil CI #313 ile merge edilebilir.** Beş negatif test ve `ReviewHeadCommit` kaydı kalıcı değer taşıyor; §43 Ö4 kapandı.
3. **İki geçişli sınırlı deneme uygun; ertelenmiş tek geçişli tasarım şimdi gerekmiyor.** Mevcut `Run()` zaten iki döngülü:
   - 1. döngü: kimlik/sınıflama nedenleri, tüm satırlar için;
   - aradaki adım: ters indeks;
   - 2. döngü: her satır için önce ReferenceUnresolved, sonra alan ve spline nedenleri.

   Yeniden ayrıştırmalı iki geçiş bu yapıya birebir oturur; Occurrence sırası kendiliğinden korunur. Ertelenmiş kısıt modeli daha fazla sıralama mantığı ve risk getirir. Yalnız iki geçiş tepe kazancı verip maliyeti kabul sınırını aşarsa incelenmeli. Deneme koşulları:
   - 1. geçişte yalnız B'nin izin listesindeki bileşen parametreleri tutulsun; dört negatif test bu listeyi zaten koruyor;
   - deneme önce atılabilir dalda/tanılama kopyasında yapılsın;
   - gerçek ürün PR'ı ayrıca incelensin.
4. **A kabul sınırları** (R03 ana ölçüt; 20 dosya, iki tur, ayrı süreçler; Linux ve Windows ayrı raporlansın):
   - **Doğruluk (kesin):** 20 + 13 + 5 vakada sıralı karar/nedenler birebir; C1, A1, pinler ve revizyonlar değişmez.
   - **Tepe (ana amaç):** R03 tüm-örnek süreç tepesi her iki turda en az %15 düşmeli (Linux 480 → ≤ 408 MB). Daha azı “kazanç yok” sayılır ve A reddedilir.
   - **Sıcak süre:** R03 medyan artışı ≤ %20 (≤ \~4,6 s). 1 s üzerindeki her dosyada ≤ %25. İlk çağrı 10 s tavanını aşmamalı; 5 s hedefine göre durum ayrıca yazılsın.
   - **Sıcak tahsis:** R03 artışı ≤ %30 (≤ \~1,85 GB).
   - **Tutulan heap:** yakalama sonrası tutulan bellek ±1 MiB içinde.
   - **Bir kerelik başlatma:** süreç başına ≤ 1 MiB ek tahsis; ayrı raporlansın, sıcak ölçümle karıştırılmasın.
   - **Gürültü kuralı:** süre farkı, iki tur arası yayılımdan küçükse “değişim yok” sayılsın; tepe kriteri her iki turda ayrı ayrı sağlanmalı.

   Tepe kazanılır ama süre veya tahsis sınırı aşılırsa otomatik red değil: takas sahip kararına sunulsun. 512 MiB'nin altına inmek ilk tüketicinin önkoşulu, sürede ise 10 s tavana göre pay var.

**Sonuç:** PR #146 kabul. A yalnız atılabilir deneme olarak yetkilendirildi; ürün değişikliği ayrı inceleme ister. #141 ve M2 açık.

## §45 — Ara değerlendirme: M2/B6 ilerlemesi (26.11.2026)

**Durum.** `main` = 7aebe6d (#146). Açık: #147 (A denemesi, merge edilmeyecek; CI #316 yeşil), #141 (B6), #137 (R-U v2). Repo'da kanıt 856 dosya / 8,1 MB, kaynak 308 dosya / 0,9 MB.

### Kazanılanlar

- **Güvenilir kanıt zinciri:** envanter → başlık/birim → zarf → R-U precheck → hedef sözleşmesi → hedef üreticisi zinciri kuruldu. Zincir fail-closed, sahipli (C1), hash-pinli ve deterministik; tüketicisiz olarak `main`'de.
- **Maliyet görünür ve azalıyor:**
  - Windows R03 sıcak yakalama \~4,9–6,1 s'den \~3,6–3,7 s'ye indi.
  - A denemesiyle süreç tepesi 531 → 381 MB (%28) düştü. Bu, 410 MiB pay hedefinin altında.
- **Disiplin:** negatif sonuç (B) kabul edilip geri alındı; her adımda karar/neden eşitliği kanıtlandı; eski kaynak profilleme riski kapatıldı.

### Riskler ve zayıf yönler

- **Değer teslimi gecikiyor.** Son \~48 saatte B6 için 8 PR açıldı; kullanıcıya görünen yeni yetenek yok, ilk tüketici hâlâ bloke.
- **Kalıcı maliyet yüksek.** Hedef denetimi, taban yakalamaya göre \~5× süre ve A ile \~3,7× tahsis ekliyor. R03 ilk çağrısı \~5,1 s ile 5 s hedefinin sınırında.
- **İlk tüketici önkoşullarının çoğu başlamadı:**
  - gerçek Worker sürecinde ölçüm;
  - 16 GB makinede özel 20 dosya;
  - süreç dışı sınır zorlama (Job Object) ve aşım hata tasarımı.
- **Birikmiş açık kalemler:** R-U v2 (#137), U1, B2, A4, N2, N3, R03 sahip onayı, fiziksel smoke ve §39 Ö1–Ö3 nit'leri.
- **Kanıt şişmesi:** kanıt kaynağın \~9 katı. PR başına on binlerce satırlık JSON, incelenebilirliği düşürüyor.
- **Benim incelememdeki hatalar:** §39 ekindeki yanlış “CI'sız merge” tespiti (düzeltildi) ve §43'te toleranssız kabul eşiği (§44'te düzeltildi).

### #147 için açık sorunun cevabı

§44'teki “süreç başına ≤ 1 MiB” sınırı, **A'nın getirdiği artışı** kastediyor, toplam başlatma tahsisini değil. A'nın artışı 37–69 KB olduğu için sınır içinde.

**Takas önerim:** %35 toplam tahsis artışının karşılığında %25–28 tepe düşüşü kabul edilmeli. Bağlayıcı kısıt tepe; sürede ölçülebilir gerileme yok. Karar sahibindir.

### Önerilen yol (öncelik sırasıyla)

1. A takas kararını ver; Windows 20 dosya kitini 16 GB makinede çalıştır. Geçerse A ürün PR'ını aç.
2. **Mikro optimizasyonu orada durdur.** Tepe ≤ 410 MiB sağlandıktan sonra yeni bellek turu açılmasın.
3. Kalan ilk tüketici önkoşullarına geç: gerçek Worker ölçümü ile sınır zorlama ve hata tasarımı. #141 bunlarla kapansın.
4. İlk tüketiciyi dar kapsamla tasarla. M2'nin asıl değeri burada.
5. Kanıt hijyeni: büyük ham JSON'u depo yerine hash'i depoda kalan sürüm eki veya artifact'a taşı. Depoda özet ve hash yeterli.
6. Açık kalemleri (#137, U1, B2, A4, N2, N3) tek listede sınıflandır: ilk tüketiciyi bloke edenler ve sonraya kalabilecekler.

**Genel değerlendirme:** Teknik kalite ve kanıt disiplini yüksek; risk artık doğrulukta değil, odak ve teslimde. Sonraki hedef “daha fazla ölçüm” değil, ilk tüketiciye giden kalan üç önkoşulu kapatmak olmalı.


## §50 — MPC-B6-02-TR01-R00: B0/A0 ortak ve ayrı optimizasyon araştırması

**Doğrulama kapsamı (bağımsız):**

- main = `3dc2707` (#150). Son okumadan beri değişmemiş; B0 `7aebe6d` ile `src/` ve `tests/` farkı yok.
- PR #147 açık ve draft; head = A0 `6e560cd`.
- E0 `6db634b` A0'ın torunu; yalnız kanıt ekliyor.
- CI316 (A0, pull\_request) ve CI322 (main, push) başarılı.
- Parser blob'u `4f54db9` B0 ve A0'da aynı.
- İki kanıt arşivinin SHA-256'sı README ile eşleşiyor. İçerideki 292 (Linux) + 182 (Windows) dosyanın hash'i: uyumsuzluk 0.

### Doğrulanmış

- **Ölçümler birebir:** ham ölçüm kayıtlarından yeniden hesapladım.
  - R03 tepe: Linux 473,37→356,20 ve 479,16→342,46 MB; Windows 531,15→381,02 ve 531,80→380,70 MB.
  - Windows ortalaması 506,85→363,22 MiB.
  - Warm allocation +%35,36.
  - Linux'ta 8/20 dosya %30'u aşıyor: 2\_…2210, BACK PLATE (+%36,75), BACK\_PLATE\_ORIGINAL, CAVITY BASE, CAVITY STEEL, CORE BAS, CORE STEEL, R03.
  - Windows'ta 8/9 dosyada tepe artışı var: R02 ortalama +%9,49, T103 +%7,81.
  - Türetilen hedefler doğru: −%3,95 (\~76 MB), −%4,94, −%19,1.
- **Allocation deterministik:** iki denemede bayt bayt aynı. Bu yüzden allocation farkı gürültü değil, kesin bir değer.
- **SR-01 (A0 saklama listesi):** A0'da `P()` ve `Parts` erişimlerinin tamamını taradım. Geçiş 2'den sonra okunan her bileşen listede: GLOBAL\_UNIT/UNCERTAINTY\_ASSIGNED\_CONTEXT, UNCERTAINTY\_MEASURE\_WITH\_UNIT, SI\_UNIT, SHAPE\_REPRESENTATION ve ADVANCED\_BREP\_SHAPE\_REPRESENTATION (sözleşmedeki tüm ShapeRepresentation bileşenleri), SRR, SDR, PDS, PD, AXIS2\_PLACEMENT\_3D, STYLED\_ITEM, PLA.
  - `ContainsKey(LENGTH/PLANE_ANGLE/SOLID_ANGLE_UNIT)` anahtar korunduğu için çalışıyor.
  - Signature ve References sıkıştırmadan önce hesaplanıyor.
  - Doğrulama sırası B0 ile aynı iki döngüde.
  - FormatException veren satırlar B0'da olduğu gibi `_rows`'a girmiyor.
  - Yeniden ayrıştırma, geçiş 1'de başarıyla ayrıştırılmış aynı değişmez metni kullanıyor.
  - Sonuç: ileri referans, bilinmeyen/kısmi satır ve neden sırası korunuyor.
- **SR-02:** grouping `Index` B0 ve A0'da hiç okunmuyor. `Row.Rule` src ve tests'in hiçbir yerinde okunmuyor.
- **SR-03:** parser ve parametre türleri aynı derlemede (MPC.Connectors.Step); internal sahiplik aktarımı InternalsVisibleTo gerektirmez. Parser'ın tüketicileri ise geniş: ana içe aktarma yolu (StepImportApplicationService), A1 (ImportUnitPrecheck), HeaderUnitObservation, ManufacturingRegionImportService ve semantik işleyiciler.

### Bulgular

- **T1 — Yüksek — Strateji ve kapsam (hipotez değil, karar meselesi).**
  - Araştırma, allocation sınırını tutturmak için yeni bir optimizasyon turu açıyor. §44'teki %30 sınırını sahip takası çıkışıyla tasarladım. §45'te tepe sağlandıktan sonra mikro optimizasyonun durmasını önerdim.
  - A0, capture-probe'da R03 tepesini zaten \~410 MiB hedefinin altına indiriyor (Windows \~363 MiB).
  - M2'yi bugün bloke edenler allocation değil:
    - sahibin takas kararı,
    - 16 GB makinede Windows20 ölçümü,
    - gerçek Worker tepesi,
    - harici sınırlama (B6-03).
  - Düzeltme: C/A araştırması kapı olmayan, düşük öncelikli bir paralel iş olarak yeniden çerçevelenmeli.
- **T2 — Yüksek — Startup yorumu "açık" denmiş, ama §45'te cevaplandı.**
  - "≤1 MiB", A'nın getirdiği artışı kastediyor. Ölçülen artış en çok 69.216 B (Linux) ve 37–62 KB (Windows): PASS.
  - Toplam yorum zaten uygulanamaz: rapora göre baseline'ın kendisi de mutlak proxy'de 1 MiB'yi aşıyor.
  - `evaluate_a.py` (6db634b, satır 34) `StartupProxyPass = cstart <= MiB` ile **mutlak** değeri kullanıyor. Artış değerine çevrilmeli; mutlak değer yalnız bilgi olarak raporlanmalı.
  - Ana karar etiketi "OwnerTradeoffRequired" retained ve startup bayraklarını gölgeliyor (satır 45). TR'nin R04'ü doğru tespit. Çoklu etiket listesine geçilmeli.
- **T3 — Orta — A0, Dictionary'yi gezinirken değiştiriyor.**
  - `foreach (var (id,row) in _rows)` içinde `ValidateTransientRow`, `_rows[id]`'ye iki kez yazıyor. `CompactParameters` da `parts`'ı gezinirken `parts[component]`'e yazıyor.
  - .NET 8'de çalışıyor (CI316 tüm yolu koşturdu). Ancak belgelenmiş garanti yalnız Remove ve Clear için; mevcut anahtarın üzerine yazmak bir uygulama ayrıntısına dayanıyor.
  - Ürünleştirmeden önce: `_rows` hiç değiştirilmemeli. `P()` önce tek bir geçici satır alanına baksın, ardından `_rows`'a. Sıkıştırma yeni bir sözlük kurmalı.
  - Bu düzeltme A07A'yı da kapsar.
- **T4 — Orta — Adaylar ölçümle değil, sezgiyle sıralanmış.**
  - Grouping `Index`'i kaldırmak ihmal edilebilir. Asıl maliyet `GroupBy`+`OrderBy`'ın 135.828 tek elemanlı grubu oluşturup geçiş 1 boyunca tutması. C01 buna yeniden odaklanmalı: sıralı tek geçiş ve yinelenen kimlik sayımı.
  - C02 (`Row.Rule`, satır başına \~16 B ≈ 2 MB): doğru ama küçük.
  - C04'teki "güvenilmeyen sayı" gerekçesi yanlış: `Entities.Count`, zaten oluşmuş listenin gerçek sayısı. `EnsureCapacity` güvenli.
  - Yeni aday C08: `_incoming`'de hedef başına bir `List<string>` var (\~135 bin liste). Çoğu hedefin 1–2 kaynağı olduğu için kompakt bir temsil kullanılabilir.
  - Parser, iç içe her düğüm için `rawText.Substring` ile ayrı metin kopyası tutuyor. Büyük pay muhtemelen burada (C06), ama bu hipotez.
  - Düzeltme: önce **E0 — tür bazında allocation profili** (mevcut B6HeapProbe'un CLR örnekleri; R03, B0 ve A0). Adaylar buna göre sıralanmalı.
- **T5 — Düşük/Orta — Küçük dosyalardaki tepe artışı sistematik.**
  - İki denemede aynı yönde: Windows 8/9, Linux'ta küçük dosyalarda 7/20.
  - Mutlak etki +0,3–4,8 MB. Sabit ek yükle tutarlı: statik `EmptyPayloads`, yeni kodun JIT'i, GC bütçesi.
  - 512 MiB yalnız büyük dosyalarda bağlayıcı, bu yüzden kapı etkisi yok. Ama "gürültü" diye etiketlenmemeli; rapor yüzdenin yanında mutlak MB vermeli.
- **T6 — Düşük — Bağlam eksik.** TR yalnız §44'e dayanıyor. §45 (startup cevabı, takas önerisi, "optimizasyonu durdur") ve §46–49 anılmamış.

### Aday kararları

| Aday | Karar | Sıra ve not |
| --- | --- | --- |
| **E0** (yeni) — tür bazında allocation profili | GO-TO-EXPERIMENT | 1. Ön koşul; kod değişikliği yok |
| C01 (GroupBy/OrderBy olarak yeniden kapsamlanmış) | GO | 2. Sıra ve neden eşitliği zorunlu |
| C02 | GO | 2. C01 ile aynı dilimde; küçük |
| C04 + C08 | GO | 2. Gerçek sayıyla kapasite ve kompakt `_incoming` |
| C03 | HOLD | E0 sonucuna bağlı |
| C05 | HOLD | E0 parametre listesi kopyalarını öne çıkarırsa. Yalnız internal yol; public kopya ve null kontrolleri kalır; tam parser ve import regresyonu |
| C06 | HOLD | Ana içe aktarma, A1 ve Header yollarını etkiliyor; ayrı tasarım incelemesi |
| C07 | REJECT (şimdilik) | Pooling retained ve sızıntı riski taşıyor. GC ayarları (GCHeapHardLimit vb.) optimizasyon değil, B6-03 sınırlama tasarımına ait |
| A07A (T3 düzeltmesi olarak) | GO | 2. Ürünleştirmenin ön koşulu |
| A05A | GO | 3. Tüm bileşenleri saklanan satırlar (çok sayıda AXIS2\_PLACEMENT\_3D) için yeniden ayrıştırmayı atlamak; aynı doğrulama yolu |
| A04A | HOLD → yeniden kapsamla | Yer tutucular zaten paylaşımlı. Asıl kazanç, sıkıştırılmış satırda satır başına `Dictionary` yerine paylaşılan anahtar kümesi |
| A06A | GO (yalnız tanı) | Üretimde zorla GC yok |

### Karar

- **Araştırma teslimi: CONDITIONAL.** Referanslar, sayılar ve hash'ler doğrulandı. Zorunlu revizyonlar:
  - T1: yeniden çerçeveleme;
  - T2: §45 yorumunun işlenmesi ve `evaluate_a.py` düzeltmesi;
  - T4: E0'ın eklenmesi;
  - T6: §45–49'a referans.
- **Sahip kararları:**
  - Allocation takası: önerim kabul (§45).
  - Startup: A artışı (§44 kriterinin sahibi olarak yorumum; istersen geçersiz kılabilirsin).
  - Kaynak bütçesi: 512 MiB değişmez, \~410 MiB pay hedefi, gerçek Worker ölçümü.
- **Fiziksel kabul: NOT RUN / HOLD.** 12 GB makine (2,71 GiB boş) yetersiz. Eksik kanıtlar:
  - 16 GB makinede Windows20, iki deneme;
  - gerçek Worker tepesi;
  - harici sınırlama ve güvenli başarısızlık.
- **Üretim / M2: NO-GO.**
- **B6-03:** allocation sonuçlarını beklemeden tasarım olarak başlayabilir (Job Object / GCHeapHardLimit, aşım hata kodları). Allocation deneyleri onu bloke etmemeli.

## §51 — MPC-B6-02-SR01-R00: İnceleme görev belgesinin değerlendirmesi

**Kapsam.** SR01'i bir inceleme talimatı olarak değerlendirdim: doğru soruları soruyor mu, yetki sınırları ve kanıt talepleri yeterli mi, karar şablonu kullanılabilir mi. SR01'in sorularına verdiğim cevaplar §50'de.

### Güçlü yanlar

- **Yetki sınırları net:** PR #147 merge edilmeyecek; üretim, tüketici ve CNC kriptografisi kapsam dışı; "deney yetkisi ≠ merge yetkisi"; "CI yeşil ≠ fiziksel kabul".
- **Referanslar doğru:** dört commit doğrulandı. Main'in değişip değişmediğini kontrol etme ve tarihsel karşılaştırmayı sabit tutma talimatı doğru.
- **Kanıt disiplini:** ham kanıtın bağımsız yeniden hesaplanması; MB/MiB, deneme ve kapsam ayrımı; erişilemeyen kanıtın açıkça işaretlenmesi; bulguların doğrulanmış / hipotez / doğrulanamamış olarak sınıflanması.
- **Doğru riskler sorulmuş:** SR-01 (saklama listesi), SR-09 (ana etiketin diğer bayrakları gölgelemesi), SR-10 (512 MiB, gerçek Worker ve harici sınırlama ayrımı). Bunların üçü de gerçek sorunlara işaret etti (§50 T2, T3).
- **Owner kararlarının ayrı tutulması** ve "owner kararını varsaymayın" ilkesi.

### Bulgular

- **S1 — Yüksek — "Optimizasyon gerekli mi?" sorusu yok.** Soru seti adayları (C01–C07, A04A–A07A) veri olarak kabul edip yalnız "nasıl ve hangi sırayla" diye soruyor. Karar şablonuna "araştırma kapıyı etkiliyor mu, yoksa sahip takası ve Windows20 yeterli mi?" sorusu eklenmeli. Bu soru olmadan inceleme, §45'te durdurulmasını önerdiğim döngüyü yeniden başlatmaya yatkın.
- **S2 — Yüksek — Bağlam eksik.** Yalnız §39–44 isteniyor. §45 startup yorumunu cevapladığı ve takas önerisini verdiği halde talep listesinde yok. SR-08 aynı soruyu ikinci kez soruyor. Referans aralığı §39–49 olmalı.
- **S3 — Orta — Ölçüme dayalı önceliklendirme şartı yok.** Her aday için GO/HOLD/REJECT isteniyor, ama adayın beklenen payını gösteren bir ön ölçüm istenmiyor. Şablona "tür bazında allocation payı ve kaynağı" alanı eklenmeli (§50 E0).
- **S4 — Orta — Durma ölçütü ve zaman kutusu yok.** B6 için "hangi sonuçta araştırma kapanır" tanımlanmamış (örneğin sahip takası kabul edilirse allocation araştırması kapı dışına çıkar). Bir zaman kutusu ya da en fazla bir deney turu sınırı eklenmeli.
- **S5 — Orta — Fiziksel engel için alternatif sorulmuyor.** 16 GB makine yoksa ne olacağı (ödünç makine, ya da 16 GB'a eşdeğer kısıtlı bir ortam ve bunun sınırları) sorulmuyor. M2'nin asıl darboğazı bu.
- **S6 — Düşük — Allocation'ın deterministik olduğu belirtilmemiş.** SR-07 "gürültü" değerlendirmesi istiyor. Oysa allocation iki denemede bayt bayt aynı; gürültü yalnız süre ve tepe için geçerli. Ölçüt bu ayrımı açıkça yapmalı.
- **S7 — Düşük — Çıktı yeri belirtilmemiş.** İncelemenin nereye yazılacağı (SR02 bölüm numarası ya da ayrı belge) ve revizyon akışı (TR01-R01) tanımlanmamış.

### Karar

**SR01: PASS — iyileştirmelerle.** Talimat, güvenilir ve denetlenebilir bir inceleme için yeterli; bu inceleme onunla yapıldı. Sonraki görev belgelerinde (SR02 vb.) uygulanması gereken düzeltmeler:

- S1: "optimizasyon gerekli mi" sorusu;
- S2: §39–49 referans aralığı;
- S3: ölçüme dayalı önceliklendirme alanı;
- S4: durma ölçütü ve zaman kutusu;
- S5: fiziksel engel için alternatif seçenekler.

## §52 — B6-03 paketi (TR01/ADR01/VM01/SR01-R00) — 17 Aralık 2026

Taban: main `3dc2707`; `evidence/B6-02R01-evaluator` `0637bbd`; PR #147 `6e560cd` açık/draft. B6-03 için kod, branch veya PR yok. Tam rapor: [MPC-B6-03 Senior Review Raporu](https://claude.ai/artifact/RR4mc1NeawTbohAWDxqzKq).

- **Nihai görüşler:** (1) Belge yeterliliği FAIL (kapanış tabanı olarak; taslak olarak kabul); (2) Mimari tasarım CONDITIONAL; (3) Uygulamaya geçiş CONDITIONAL (C1–C4); (4) Fiziksel kabul HOLD; (5) Production/M2 NO-GO.
- **Kritik/Yüksek:** F-01 izlenebilirlik 0/52, 0/44, 0/11; F-02 doğrulanamayan sayıların taşınması; F-03 512 MiB metriği tanımsız (B6 ölçümleri PeakWorkingSet64, Job Object commit, GCHeapHardLimit yalnız managed heap); F-04 limit aşımı sözleşmesi yok.
- **§50 eki:** Startup kontrolü `2d730de` ile artışa çevrildi (`cstart-bstart<=MiB`); CI 49788790017 success. §50 startup bulgusu KAPANDI.
- **T6:** §44–§49 metni bu dokümanda. Repoya Markdown olarak alınması T6’yı kapatır.
