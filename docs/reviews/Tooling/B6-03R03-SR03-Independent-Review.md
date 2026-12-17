# MPC-B6-03R03 — Bağımsız Senior Teknik İnceleme (SR03)

**İnceleme kodu:** MS-06-A05 / SR03
**Tarih:** 17.12.2026
**İnceleme tabanı:** `ec9dc9107127d50d95f3186f703587a596437319` (docs/B6-03R01-evidence-recovery)
**Product main:** `3dc27076e226f02edf8e44ffab9de879bd965d2e`
**Kapsam:** Kod değişikliği, commit, PR yorumu veya merge yapılmadı. Salt okuma.

---

## 0. Yöntem ve doğrulama sınırları

Tüm dallar `dengwensha/MPC-Platform` üzerinden çekildi; her paket main'e göre merge-base'ten diff'lendi ve kaynak kod satır satır okundu.

| Kontrol | Sonuç | Durum |
|---|---|---|
| Yedi inceleme SHA'sının dal uçlarıyla eşleşmesi | ec9dc91, 32b9eac, 1d69d26, b46a75d, 58aa120, 136c3e9, cbb4cbb — hepsi ilgili dalın HEAD'i | Doğrulandı |
| PR #152 yalnız doküman | main..ec9dc91 arasında `docs/` dışında değişen dosya yok (21 dosya, +2212) | Doğrulandı |
| SR02 B6 arşivi | SHA-256 `6dc0663b…bf29b64a`, blob `ef463413…` yeniden hesaplandı, eşleşiyor | Doğrulandı |
| PR #154 kaynak pin'leri | Eski hash'ler main içeriğiyle, yeni hash'ler dal içeriğiyle eşleşiyor (BOM çıkarılmış, LF normalize) | Doğrulandı (2/2) |
| PR #155 TargetProducer pin'i | `CC559C06…` dal içeriğiyle eşleşiyor | Doğrulandı |
| PR #153 issuer imzaları | `InventoryEvidenceGate.Evaluate` ve `TargetEvidenceGate.Evaluate` gerçekten `(InventoryEvidence?, ImportSession?)` alıyor | Doğrulandı |
| PR durumları (draft/open), check-run sonuçları, CI artefaktları | Bu oturumda GitHub API erişimi yok | **NOT VERIFIED** — yazar beyanı (A01 run ID'leri) |
| P1/P2/P3 sayısal sonuçları | Repodaki JSON alıntılarından okundu; artefakt ZIP'leri indirilmedi | Kısmen (yazarın log alıntısı) |

---

## 1. Özet karar tablosu

| Alan | Karar | Kısa gerekçe |
|---|---|---|
| N01 Resident gözlenebilirlik | **Fizibilite kapandı / entegrasyon açık** | Çıkış sonrası okuma çalışıyor. Ancak P3 kütüphanesi süreç tutamacını hemen kapatıyor; ürün tasarımında okuma yapılamaz (SR03-01). |
| N02 GC ve Job | **Doğru yönetildi / kritik yol** | %75 → 384 MiB doğrulandı. R03 probe tepesi 381 MiB; gerçek Worker'ın bu sınırda OOM'a düşme riski en önemli açık risk (SR03-02). |
| N03 Kaynak hatası | **Yönetilen yol kapandı (koşullu) / native açık** | Dört filtre doğru ve Worker yolundaki tek catch-all'lar bunlar. Region yolu testsiz, iki filtre pin'siz, yığın kodu fiilen ulaşılamaz. |
| N04 Worker yaşam döngüsü | **Büyük ölçüde karşılandı** | Kill-on-close, breakaway reddi, isimli mutex çalışıyor. Mutex özyinelemeli; atama öncesi boşluk yapısal olarak kapatılabilir (SR03-05/06). |
| N05 Supervisor mimarisi | **Kapatılabilir** | Aynı netstandard2.0 baytları net48/net8'de çalıştı. Süreç dışı supervisor'a bugün kanıtlanmış ihtiyaç yok. |
| N06 VM matrisi | **Yeterli (delta olarak)** | Dört boşluk aile içi iddia olarak eklendi; FMTV düzeltildi. Bu raporun yeni maddeleri eklenmeli. |
| N07 Kanıt bütünlüğü | **Kısmi** | SR02 ve re-review arşivi doğru. İlk rev8 hâlâ yok; bu artık mühendislik kapısını değil yalnız G1'i bağlıyor. |
| N08 Kapsam orantısı | **PASS** | Yeni aile, proje veya format yok; VM-027 ertelemesi kabul. |
| ADR001–004 R01 | **CONDITIONAL** | Yön dördünde de doğru; metinler R00 + delta olarak dağınık. Birleştirilmiş R01 metni gerekli. |
| PR #153 | **KABUL** (CI exact-SHA koşuluyla) | Sınırlı, davranış değiştirmeyen, doğru hedefli testler. |
| PR #154 | **KOŞULLU KABUL** | Üç küçük, merge öncesi düzeltme (§4.2). |
| T3 (#155) | **Teknik olarak doğru / ürün PR'ı için 4 önkoşul** | D01, %37,42 artışı kapsamıyor; Owner kararı gerekli. |
| **G4** | **HOLD** | Ancak çıkış yolu artık tamamen belirli: §7'deki beş maddelik liste tamamlanınca yalnız readback ile CONDITIONAL'a geçer. |
| G5 / G6 / M2 / Production | HOLD / NO-GO | Değişiklik yok. |

---

## 2. Bulgu bazlı değerlendirme (N01–N08)

### N01 — Resident tepe gözlenebilirliği

**Kaynak:** `experiment/B6-03R03-MS03-P1-observability` @ b46a75d, `tools/ci/B6P1/Invoke-P1.ps1`; P2 @ 58aa120.

**Doğrulanan:**
- P1, `Process.Handle` açık tutularak çıkış sonrası `GetProcessMemoryInfo` ile `PeakWorkingSetSize` okuyor. 6/6 denemede okuma başarılı ve her biri canlı örneklerin maksimumundan büyük veya eşit.
- P2 aynı okumayı .NET 8 çocuk, Job altında ve yönetilen OOM ile çıkışta da yapıyor (6/6).

**Sınırlar (yazar da belirtmiş, katılıyorum):**
- P1 çocuğu PowerShell/.NET 10; job ataması CLR başladıktan sonra. P1 oracle'ı (`PostExit ≥ liveMax`) yalnız okunabilirliği ve monotonluğu gösterir; kapanış ve serileştirme sırasındaki tepeyi yakaladığını kanıtlamaz. Bunu bir oracle zaten kanıtlayamaz; kabul edilebilir.
- Zorla sonlandırma (TerminateJobObject / kill-on-close) sonrası okuma test edilmedi.

**Yeni bulgu SR03-01 (Yüksek): P1 ile P3 tasarımı birbiriyle uyumsuz.**
`B6P3.Library.Lease.Start` (Lease.cs, `finally` bloğu) `pi.Process` tutamacını süreç başlar başlamaz kapatıyor ve yalnız PID döndürüyor. ADR-001'in kabul metriği çıkış sonrası okumayı **açık tutulan tutamaç** üzerinden yapabiliyor. Ortak kütüphane bu haliyle ürüne alınırsa resident tepe hiç okunamaz; ADR-001 kuralı gereği kabul de verilemez. PID'den yeniden `OpenProcess` çözüm değildir (PID yeniden kullanımı).
**Düzeltme:** Kütüphane, Worker süreç tutamacını (en az `PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE`) terminal karara kadar sahiplenmeli; tepe okuma, tutamaç kapanmadan önce kütüphanenin içinde yapılmalı.

**Ek gözlem:** P1'de resident ile commit arasında ~47 MiB fark var (104,7 MB WS ve 55,3 MB commit, 16 MiB denemesi); P2'de fark ~12 MB. Paylaşılan imaj sayfaları resident'a girip commit'e girmiyor. Bu, iki bağımsız metrik kararını (ADR-001 madde 1–2) ölçümle destekliyor.

**Karar:** Fizibilite kapandı. Kalan: gerçek Worker + zorla çıkış + tutamaç sahipliği (VM-002).

### N02 — GC ve Job Object

**Kaynak:** P2 @ 58aa120, `tools/ci/B6P2/Program.cs`; sonuç `B6-03R03-MS03-P2-Synthetic-Result.md`.

**Doğrulanan (koddan ve log JSON'undan):**
- Süreç `CREATE_SUSPENDED` (flag 4) ile oluşturuluyor, CLR yüklenmeden job'a atanıyor, sonra devam ettiriliyor. Doğru.
- Job512 varsayılan: `TotalAvailableMemoryBytes = 402653184` (384 MiB), 47 × 8 MiB sonra yönetilen OOM. Job commit tepesi 408.846.336 bayt (~390 MiB), 512 sınırının çok altında.
- Açık 320 MiB: 335.544.320 bayt bildirildi, 39 parça, yönetilen OOM.
- Her denemede ortamdaki `DOTNET_/COMPlus_GCHeapHardLimit*` değişkenleri temizleniyor. Bu ürüne taşınması gereken bir gereklilik (aşağıda).

**Değerlendirme:** "Gerçek R03 olmadan GC limiti seçilmez" kararı doğru. Ama riskin büyüklüğü belgede yeterince öne çıkmıyor:

**Yeni bulgu SR03-02 (Kritik): R03, varsayılan GC sınırının hemen altında.**
T3 sonrası R03 probe resident tepesi 399.450.112 bayt (~381 MiB). Job512 altında varsayılan GC heap sınırı 384 MiB. Probe resident'ı yönetilen heap ile aynı şey değil, ama aralık bu kadar dar olduğunda gerçek Worker'ın R03'te yönetilen OOM'a düşmesi ya da GC'nin sürekli çalışması olasılığı ciddi. Bu olursa:
- ADR-001'in 512 MiB resident ölçütü pratikte bağlayıcı olmaz; bağlayıcı sınır GC limiti olur.
- T3 "isteğe bağlı optimizasyon" olmaktan çıkar. T3'süz R03 (baseline 532.885.504 bayt ≈ 508 MiB) Job512 altında kesin olarak başarısız olur.

**Düzeltme / ürün gereklilikleri:**
1. P2-R (gerçek Worker, R03, aynı runner): sınırsız / Job512 varsayılan / Job512 açık değer, her birinde süre, Gen0/1/2 sayıları, resident ve commit tepesi, sonuç. Bu, GC kararının **tek** önkoşulu.
2. Ürün başlatıcısı ortamdaki `DOTNET_GC*` ve `COMPlus_GC*` değişkenlerini temizlemeli; açık değer seçilirse Worker'ın `runtimeconfig.json` dosyasında sabitlenmeli (çevre değişkeniyle değil).
3. Worker, etkin değeri (`GC.GetGCMemoryInfo().TotalAvailableMemoryBytes`) sonuç tanılamasına yazmalı. P2 bunun çalıştığını gösterdi.

**Karar:** N02 sentetik olarak kapandı. R03 gerçek ölçümü G4'ün kritik yolu.

### N03 — Kaynak hatası

**Kaynak:** PR #154 @ 1d69d26 (152c0de, 253ee2c, 1d69d26).

**Doğrulanan:**
- Dört catch bloğu (`StepImportApplicationService.cs:73`, `StepDataEntityReader.cs:85`, `StepHeaderReader.cs:52` ve `:127`) artık `when (exception is not OutOfMemoryException and not InsufficientExecutionStackException)` filtreli. `InsufficientMemoryException`, `OutOfMemoryException`'dan türediği için o da kapsanıyor.
- `src` altındaki tüm `catch (Exception` / çıplak `catch` blokları tarandı: Worker yolunda kalan diğerleri ya filtreli (IO/Json/NotSupported), ya yeniden fırlatıyor (`TopologyBuilder` ×3, `StepCanonicalMappingOperation`), ya da yalnız loglama (`WorkerFailureLog`). **Worker yolunda OOM yutan başka catch-all yok.** Bu, N03'ün kod düzeyindeki iddiasının tam olduğunu gösteriyor.
- `StepHeaderReader:127` artık `exception.Message` yerine sabit metin yazıyor; tanılama kodu (`STEP_HEADER_PARSE_FAILED`) değişmedi.
- Host, sonuç dosyasını okumadan önce çıkış kodunu sınıflandırıyor; test, mevcut bir başarı yükü olsa bile reddi doğruluyor.
- 20/21, mevcut `WorkerExitCodes` (0, 2, 3, 10, 11, 12) ile çakışmıyor.

**Bulgular:**
- **SR03-03 (Orta, merge öncesi):** `RegionSourceValidationHostCommand` ve `RegionSourceValidationWorkflow` içindeki yeni kaynak dalları hiç test edilmiyor. Diff'te yalnız `StepImportHostCommandTests` eklendi.
- **SR03-04 (Orta, merge öncesi):** Dört filtrenin hiçbiri doğrudan test edilmiyor (testler Worker sınırına enjekte ediyor). Hash pin'leri `StepDataEntityReader` ve `StepImportApplicationService` dosyalarını koruyor; `StepHeaderReader.cs` (iki filtre) **ne pin'li ne testli**. Filtre sessizce kaldırılırsa hiçbir test kırılmaz.
- **SR03-05a (Düşük, merge öncesi):** Çıkış kodu kayıtları iki yerde: `MPC.Worker.WorkerExitCodes` ve `MPC.Contracts.ResourceFailure`. Ayrıklığı koruyan bir test eklenmeli.
- **SR03-05b (Bilgi):** Kodda `RuntimeHelpers.EnsureSufficientExecutionStack` çağrısı yok. .NET derin özyinelemede `InsufficientExecutionStackException` değil, `StackOverflow` ile süreci sonlandırır (0xC00000FD). Yani 21 kodu ve "kapasite aşıldı" mesajı pratikte neredeyse hiç üretilmez; yığın taşması genel bir hata olarak raporlanır. Bu fail-closed'dur, güvenlik sorunu değildir. Ama UX-ERR-01 belgesi yığın taşmasını kapsadığı izlenimi vermemeli. İstenirse özyinelemeli ayrıştırıcıya `EnsureSufficientExecutionStack` eklenir; bu ayrı bir karar.
- **SR03-05c (Bilgi, C1 uygulamasına not):** "Close other applications" önerisi, job sınırı devreye girdikten sonra yanıltıcı olur. O noktada bellek mesajı yeniden ele alınmalı.

**İki bağımsız sinyal — uygulanabilirlik değerlendirmesi:**
P2 verisi bu konuda belirleyici. Varsayılan GC limiti (384) job sınırından (512) küçük olduğu için yönetilen OOM her zaman önce gelir; job commit tepesi ~390 MiB'de kalır. Sonuç:
- **Sinyal A (çıkış 20):** Yönetilen bellek reddini kapsar. PR #154 ile uygulandı.
- **Sinyal B (`PeakJobMemoryUsed` sınıra yakın):** Yönetilen OOM'da tetiklenmez; yalnız native commit reddini kapsar. Yani iki sinyal birbirini tekrar etmiyor, **tamamlıyor**. Öneri uygulanabilir.
- Sinyal B'nin eşiği (sınır − pay) bugün belirlenemiyor. Native reddin hangi commit seviyesinde gerçekleştiği ölçülmeli: **P2b** — Job512 + varsayılan GC altında `Marshal.AllocHGlobal`/`VirtualAlloc` ile native ret, ret anındaki `PeakJobMemoryUsed` kaydı.
- Ek, tek başına yeterli olmayan sinyal: IOCP üzerinden `JOB_OBJECT_MSG_JOB_MEMORY_LIMIT`. Microsoft bu bildirimlerin teslimini garanti etmiyor; yalnız ek ret nedeni olarak kullanılmalı.
- Kural değişmez: herhangi bir sinyal varsa ret; sinyal yokluğu, ihlal olmadığını kanıtlamaz (ADR-002 korunuyor).

**Karar:** N03 yönetilen yol için kapanabilir (§4.2 düzeltmeleriyle). Native yol: P2b'ye bağlı, açık.

### N04 — Worker yaşam döngüsü

**Kaynak:** P3 @ 136c3e9, `tools/ci/B6P3/Library/Lease.cs`, `Client/Program.cs`.

**Doğrulanan:** `KILL_ON_JOB_CLOSE` (0x2000) set ediliyor ve okunarak teyit ediliyor; breakaway bayrakları (0x1800) kapalı olarak doğrulanıyor; `CREATE_BREAKAWAY_FROM_JOB` denemesi error 5 ile reddediliyor; job tutamacı devralınmıyor (`inherit=false`); başarısız proof izni serbest bırakmıyor (`Dispose`: aktif süreç varsa terminate + `WaitEmpty`, başarısızsa mutex tutulur). Eski job varken yeniden kabul `RECOVERY_PENDING` ile reddediliyor. Orijinal FAIL (b098841) dürüstçe korunmuş. Bu, kanıt disiplini açısından örnek bir davranış.

**Önemli gözlem:** Kill-on-close ile sonlandırılan dört süreç **0** ile çıktı. ADR-002 R01 bunu doğru işledi: çıkış 0 hiçbir zaman başarı kanıtı değildir.

**Bulgular:**
- **SR03-06 (Orta): Atama öncesi çökme boşluğu yapısal olarak kapatılabilir.** `CreateProcess(SUSPENDED)` ile `AssignProcessToJobObject` arasında Host çökerse askıda, job'suz bir süreç kalır. Bu bir sınırlama ihlali değil, kaynak sızıntısıdır (süreç kullanıcı kodu çalıştırmadı). Windows 10'dan itibaren `STARTUPINFOEX` + `PROC_THREAD_ATTRIBUTE_JOB_LIST` ile süreç **doğrudan job içinde** oluşturulabilir; böylece boşluk ortadan kalkar ve "CLR'den önce atama" da kendiliğinden sağlanır. Öneri: P3-R'de doğrulanıp ADR-003'e birincil yöntem olarak yazılsın; suspended+assign yalnız yedek olsun.
- **SR03-07 (Orta): İsimli mutex özyinelemeli ve iş parçacığına bağlı.**
  - Aynı iş parçacığı `WaitOne(0)` çağrısını tekrar yaparsa mutex yeniden alınır. Aynı istemcide ikinci istek `BUSY` yerine `RECOVERY_PENDING` görür (fail-closed ama yanlış sınıflandırma). VM-C3-02 "same-client" bu yüzden açık kalmalı.
  - `ReleaseMutex` yalnız sahip iş parçacığından çağrılabilir. Host'ta `Dispose` başka iş parçacığında çalışırsa `ApplicationException` atılır; job kapanır ama izin süreç ömrü boyunca bırakılmaz.
  - Düzeltme: süreç içi tekil izin (ör. `SemaphoreSlim(1)`) + süreçler arası için sahibi açık bir mekanizma; ya da kütüphane mutex'i kendi ayrılmış iş parçacığında tutsun.
- **SR03-08 (Düşük): `RECOVERY_PENDING` durumunun çıkış yolu yok.** İsimli job, son tutamaç kapanana kadar yaşar. Sızan bir tutamaç kalıcı kilitlenme üretir. Kurtarma prosedürü (ActiveProcesses = 0 doğrulaması, operatör mesajı, Busy'den ayrı UX kodu) tanımlanmalı.
- `Local\` ad alanı oturuma özel; çapraz oturum/kullanıcı kapsamı açık (yazar da belirtmiş).

**Karar:** N04 büyük ölçüde karşılandı. SR03-06/07, ürün kütüphanesine girmeden önce çözülmeli.

### N05 — Supervisor mimarisi

**Doğrulanan:** Aynı kütüphane baytları (SHA-256 `9A1D1B9C…`) net48 (4.0.30319.42000) ve net8 (8.0.34) istemcilerinde çalıştı; çapraz runtime `BUSY` 6/6.

**Değerlendirme:** Belirtilen tehdit modelinde (işbirlikçi, desteklenen istemciler) süreç dışı supervisor'ın sağlayıp kütüphanenin sağlayamadığı somut bir gereksinim gösterilmedi. Süreç içi kütüphane IPC, eş kimliği, ACL ve replay yüzeyini tümden ortadan kaldırıyor; VM-021/025 ve RM-009 büyük ölçüde düşüyor.

**Koşullar:**
1. SR03-01 (tutamaç sahipliği) ve SR03-07 (mutex) kütüphaneye işlenmeli.
2. Yayın yetkisi kütüphanede tek, kısıtlı bir yoldan üretilmeli; VM-023'ün Application için yaptığını kütüphane için de yapan bir mimari test eklenmeli.
3. ADR-004 R00 metni hâlâ "net8 out-of-process candidate" diyor; R01 delta bunu tersine çeviriyor. Tek, birleştirilmiş metin gerekli.

**Karar:** **Süreç dışı supervisor gerekli değil.** N05 bu koşullarla kapanır. Owner kararı önerilir (O9).

### N06 — Doğrulama matrisi

A03 delta'sı dört boşluğu doğru ailelere iddia olarak ekledi (GC/job → 003/005, OOM → 003/007, probe-ve-Worker → 002, taze süreç/JIT → 019). FMTV yeniden adlandırması ve B6-C / alan C1 / CNC C ayrımı yapıldı. Tarihsel 45 → 29 eşlemesi korundu; hiçbir aile sınırlı kanıtla "kapandı" sayılmadı. Bu doğru disiplin.

**Bu rapordan eklenmesi gereken iddialar:**

| Aile | Yeni iddia | Kaynak |
|---|---|---|
| 002 | Kütüphane süreç tutamacını terminal karara kadar tutar; çıkış sonrası resident okunur (zorla çıkış dahil) | SR03-01 |
| 003 | Native commit reddi (P2b) ve `PeakJobMemoryUsed` eşiği; etkin GC değeri sonuçta kayıtlı | N03, SR03-02 |
| 004 | Job içinde doğrudan oluşturma (`JOB_LIST`); ortam GC değişkenleri temizlenir | SR03-06, SR03-02 |
| 007 | Region host yolu çıkış 20/21 → yük yok | SR03-03 |
| 014 | Çıkış kodu kayıtlarının ayrıklığı; `StepHeaderReader` filtre koruması | SR03-04/05a |
| 015 | Aynı iş parçacığı yeniden girişi → `BUSY`; farklı iş parçacığından serbest bırakma | SR03-07 |
| 017 | `RECOVERY_PENDING` kurtarma prosedürü | SR03-08 |
| 018 | T3: retained olmayan bileşenin aktif olmayan satırdan okunması fail-closed | §5 |

**Karar:** Delta olarak yeterli. G4 öncesi tek bir birleştirilmiş VM01-R02 tablosu üretilmeli (delta üzerine delta okunması hata üretiyor).

### N07 — Kanıt bütünlüğü

- SR02 B6 bölümleri: hash ve blob bağımsız olarak doğrulandı. T6 kaynak koşulu kapandı.
- Senior re-review metni: çıkarılmış metin olarak, kaynağı açıkça yazılarak arşivlenmiş. Uygun. Öneri: orijinal DOCX baytlarının SHA-256 değeri de kayda geçsin (dosyanın kendisi repoya girmese bile).
- Sabit commit'ler: tüm inceleme SHA'ları dallarda mevcut ve doğru. Draft PR durumları bu oturumda doğrulanamadı (NOT VERIFIED).
- İlk Senior rev8 raporu (bölüm 3–7) hâlâ eksik. Re-review §3, F-01..F-10'un içeriğini ve durumunu zaten tablo halinde veriyor. Bu nedenle eksik rev8 artık hiçbir mühendislik kararını belirsiz bırakmıyor; yalnız G1'in biçimsel koşulunu açık tutuyor.
- Bu inceleme talebi (MS-06-A05) ve bu rapor henüz repoda değil. İkisi de `docs/reviews/Tooling/` altına SHA-256 ile eklenmeli.

**Karar:** N07 kısmi. Owner için iki seçenek (O7): rev8 dışa aktarımını almak ya da G1'i "belgelenmiş boşlukla kapandı" olarak kabul etmek. Önerim ikincisi; mühendislik kanıtı eksik değil.

### N08 — Kapsam orantısı

Yeni format, yeni ürün projesi, yeni VM ailesi veya kapı eklenmedi. Deneyler tek dosyalık, ürün dışı ve ayrı dallarda. P3'ün orijinal FAIL'inin korunması gibi kanıt disiplini korundu. VM-027 (nötr fixture) STEP-only kapsamda gereksiz: **erteleme kabul**.
Tek uyarı: belge seti R00 + R01 delta + A01–A04 delta katmanlarından oluşuyor. Bir sonraki adımda bunların birleştirilmesi, yeni belge eklemekten daha değerli.

**Karar:** PASS.

---

## 3. ADR001–004 R01 değerlendirmesi

Durum: R01 değişiklikleri ayrı bir delta belgesinde (`B6-03R03-MS06-A02`). ADR dosyalarının kendisi hâlâ "R00 PROPOSED" ve bazı ifadeleri R01 ile çelişiyor (ADR-003 "kill-on-close candidate, not proof"; ADR-004 "net8 out-of-process candidate").

| ADR | R01 yönü | Karar | Birleştirilmiş R01 metnine eklenecekler |
|---|---|---|---|
| 001 C1 Bellek | Resident kabul metriği korunuyor (P1 ile), commit sınırı ayrı, GC değeri bekliyor | **CONDITIONAL** | Tutamaç sahipliği (SR03-01); GC kararı kuralı (O10); ortam değişkeni temizliği ve runtimeconfig; etkin GC değerinin kaydı |
| 002 C2 Hata | Fail-closed korunuyor; yönetilen OOM için 20/21; çıkış 0 başarı kanıtı değil | **CONDITIONAL** | İki sinyalli oracle'ın açık tanımı (A: çıkış 20, B: `PeakJobMemoryUsed` eşiği, C: bildirim yalnız ek neden); P2b'ye bağlı eşik |
| 003 C3 Yaşam döngüsü | Kill-on-close birincil; breakaway kapalı; ActiveProcesses = 0 | **CONDITIONAL** | `JOB_LIST` birincil oluşturma yolu (SR03-06); mutex semantiği (SR03-07); RECOVERY_PENDING prosedürü (SR03-08) |
| 004 C4 Gate | Ortak netstandard2.0 kütüphane varsayılan | **KABUL edilebilir** | Süreç dışı seçeneğin kaldırıldığının açık yazılması; kütüphane yayın yetkisi için issuer testi |

**Genel karar:** Dört ADR'nin yönü de kabul edilebilir. G4 için her ADR'nin tek dosyada, delta'sız R01 metni ve Owner kabul kaydı gerekli.

---

## 4. PR kabul kararları

### 4.1 PR #153 — Architecture Guards (32b9eac)

**Kapsam:** Tek test dosyası (`tests/MPC.Application.Tests/Inventory/B6ArchitectureGuardTests.cs`, +103). Ürün kodu değişmiyor.

**Değerlendirme:**
- Proje grafiği testi: Host'un yalnız Contracts'a bağlı olduğunu tam eşitlikle doğruluyor; Host dışındaki projelerde SolidWorks.Interop ve `MPC.Host.*` referansı olmadığını kontrol ediyor; döngü tespiti doğru (DFS, aktif küme).
- Issuer testi: karar tiplerinin sealed ve internal olduğunu, tek private kurucuyu ve setter yokluğunu doğruluyor; assembly genelinde karar tipini **doğrudan** döndüren tek metodu buluyor. Gerçek imzalarla eşleştiğini doğruladım.
- Friend assembly testi: yalnız `MPC.Application.Tests`.

**Engellemeyen iyileştirmeler (ayrı küçük PR veya G4 öncesi):**
1. Contracts tarafsızlığı test edilmiyor: `MPC.Contracts` için proje referansı olmadığı da doğrulanmalı (ADR-004 madde 3).
2. Issuer taraması yalnız doğrudan dönüş tipine bakıyor. `Task<T>`, tuple, `out` parametresi, alan veya genel sarmalayıcıdan geçen dolaylı yollar kaçar. Karar tipini imzasında **herhangi bir biçimde** içeren üyeleri tarayan bir genişletme önerilir. Yazar bunu "complete issuer path audit" olarak açık bırakmış; doğru.
3. Test yalnız `.csproj` beyanlarını okuyor; `Directory.Build.props` veya import edilen hedefler kapsam dışı (A03'te "effective build graph" olarak açık).

**Karar: KABUL.** Koşul: 32b9eac üzerinde CI'ın yeşil olduğu Owner tarafından run bağlantısıyla teyit edilsin (bu oturumda doğrulanamadı). Merge edilebilir.

### 4.2 PR #154 — Resource Failure (1d69d26)

**Değerlendirme:** Değişiklik küçük, odaklı ve doğru. Tanılama kodu ve önem envanteri değişmedi; pin güncellemeleri eski ve yeni içerikle bağımsız olarak doğrulandı. Host, sonuç okumadan önce reddediyor; transport temizleniyor.

**Merge öncesi gerekli (üçü de küçük):**
1. **SR03-03:** `RegionSourceValidationHostCommand` (çıkış 20/21 → `WorkerFailed`, `WorkerResult` null, `FailureType` = kod) ve `RegionSourceValidationWorkflow` (Türkçe mesaj) için test.
2. **SR03-04:** `StepHeaderReader.cs` için ya kaynak hash pin'i ya da iki filtrenin OOM'u geçirdiğini gösteren doğrudan test. Tercihen dört filtre için de bir test.
3. **SR03-05a:** 20/21'in `WorkerExitCodes` değerleriyle ayrık olduğunu doğrulayan test.

**Belge düzeltmesi (engellemeyen):** UX-ERR-01'e "yığın taşması (StackOverflow) süreci sonlandırır ve bu değişiklikle sınıflandırılmaz; 21 yalnız açık yığın kontrolünden gelir" notu eklensin (SR03-05b).

**Karar: KOŞULLU KABUL.** Üç madde tamamlanıp yeni exact-SHA CI yeşil olunca, delta incelemesiyle merge edilebilir. Yeni bir tam Senior turu gerekmez.

---

## 5. T3 deneyi — teknik ve performans değerlendirmesi

**Kaynak:** `experiment/B6-03R03-MS05B-T3-correction` @ cbb4cbb; ürün delta'sı yalnız `TargetProducer.cs` ve pin testi.

### 5.1 Teknik

**Doğru olan:**
- Orijinal sorun (enumerasyon sırasında sözlük değerinin üzerine yazılması) giderildi: `_rows` artık değiştirilmiyor. Geçici tam satır `_activeId/_activeRow` alanlarında tutuluyor; `finally` ile temizleniyor; iç içe çağrı `InvalidOperationException` ile engelleniyor.
- İkinci geçiş, dosyayı yeniden okumadan aynı değişmez `RawStatement`'ı yeniden ayrıştırıyor. Kaynak bütünlüğü korunuyor.
- `EmptyPayloads` yalnız sözleşme adlarından türüyor; dosya/oturum verisi önbelleklenmiyor.

**SR03-09 (Orta): Örtük değişmez, sessiz semantik kayma riski.**
`P(id, component)`, aktif olmayan bir satırın `RetainParameters` listesinde olmayan bir bileşenini istediğinde `null` değil **boş liste** döndürür. Semantik eşdeğerlik, bu listenin tam olarak "satırlar arası okunan bileşenler" kümesiyle aynı olmasına dayanıyor. Bugünkü çağrı yerlerini sözleşmeye karşı kontrol ettim: `TargetBinding.cs` içindeki tüm sabit adlı okumalar ve `SourceEntityType` ile yapılan dinamik okumalar (satır 65 ve 159; roller `ShapeRepresentation` → `SHAPE_REPRESENTATION`, `ADVANCED_BREP_SHAPE_REPRESENTATION`) listede. **Bugün tutarlı.** Ancak bu elle tutulan bir değişmez. Sözleşmeye yeni bir rol veya `P()` çağrısı eklenirse hata üretmez; yalnız sonucu sessizce değiştirir.
**Düzeltme:** Aktif olmayan satırdan retained olmayan bileşen istendiğinde `P()` fail-closed davranmalı (istisna veya ret nedeni). Ek olarak sözleşmedeki rollerden retained kümeyi doğrulayan bir test.

**SR03-10 (Orta): Dal eski tabana dayanıyor.**
Merge-base `7aebe6d` (#146), güncel main `3dc2707` değil. #155, #147'nin commit'lerini ve deney altyapısını (workflow, değerlendirici betikler, belgeler) taşıyor. CI'ın merge checkout (c80d8fe) üzerinde koştuğu belirtilmiş, bu ölçümü geçerli kılıyor. Ancak ürün PR'ı bu daldan **türetilmemeli**: main'den yeni dal, yalnız `TargetProducer.cs` + test.

### 5.2 Performans

| Ölçüt | Deneme 1 | Deneme 2 | Değerlendirme |
|---|---:|---:|---|
| R03 tepe azalması | %25,04 | %24,85 | ≥ %15 ölçütü karşılanıyor |
| R03 tepe (bayt) | 399.450.112 | 399.425.536 | ~381 MiB; 410 MiB hedefinin altında, **384 MiB GC sınırına çok yakın** (SR03-02) |
| Warm allocation artışı | %37,42 | %37,42 | ≤ %30 ölçütü başarısız; D01 referansı (%35,36) aşıldı |
| Warm süre | −205,52 ms | | Gürültü (260,84 ms) içinde; hızlanma iddiası yok, doğru |
| Incremental startup proxy | 50.592 B | 57.480 B | ≤ 1 MiB (D02) uyumlu |
| Mutlak startup proxy | FAIL | FAIL | D02 ile kriter incremental'a düzeltildi; değerlendiricinin değiştirilmemesi doğru |

**D01 bu artışı kapsıyor mu? Hayır.** D01, ölçülmüş belirli bir takası (+%35,36) "koşullu, ölçülmüş PASS değil" olarak kaydetti. T3 farklı bir kod (+%37,42) ve farklı bir tepe azalması (~%25 ve A'nın ~%28'i) üretiyor. Bir takas kararı, ölçtüğü değerin ötesine kendiliğinden genişletilemez. Gerekli olan, açık bir Owner kararı (O8 / D01-R01).

**Not:** A ile T3 farklı runner ve zamanlarda ölçüldü. Allocation'daki +2 puan ve tepedeki −3 puan, T3'ün maliyeti mi yoksa runner farkı mı, bugün ayırt edilemiyor. Owner kararından önce **aynı koşuda eşli A ve T3** ölçümü gerekli.

**Yorum:** Allocation artışının bedeli, GC'nin daha sık çalışması. Sınırlı bir GC heap'inde tepe düşüklüğü allocation hızından daha önemlidir; bu yüzden takas teknik olarak savunulabilir. Ama karar Owner'ındır ve P2-R verisiyle verilmelidir.

### 5.3 Ayrı ürün PR'ı öncesi gerekli doğrulamalar

**PR açılmadan önce:**
1. Güncel main'den yeni dal; yalnız `TargetProducer.cs` + pin testi (SR03-10).
2. SR03-09 fail-closed koruması ve retained küme testi.
3. Aynı CI koşusunda eşli A ve T3 ölçümü (R03 dahil dokuz dosya, iki deneme).

**Merge öncesi:**
4. 9 + 13 + 5 semantik eşitlik ve tekrar eşitliği, ürün PR'ının exact SHA'sında.
5. Owner D01-R01 kararı (madde 3'ün verisiyle).
6. Exact-SHA CI yeşil.

**Merge için gerekmeyen, G5'e ait olan:** Windows private20 ve gerçek Worker bütçesi. T3 bir semantik koruyucu yeniden düzenleme olarak merge edilebilir; bellek kabulü iddiası G5'e kadar açık kalır.

PR #147 ve #155: **DO NOT MERGE** kararı devam ediyor.

---

## 6. Açık kritik risklerin önceliklendirilmesi

| Öncelik | Risk | Kayıt | Neden bu sırada | Kapatan iş |
|---|---|---|---|---|
| 1 | R03 gerçek Worker'ın Job512 / 384 MiB GC altında yönetilen OOM'a düşmesi | RM-015, RM-012, SR03-02 | Sonucu C1'in bağlayıcı sınırını ve T3'ün zorunluluğunu belirliyor | P2-R |
| 2 | Kütüphanede resident tepe okunamaması (tutamaç kapatılıyor) | RM-002, SR03-01 | ADR-001 kabulünü ölçülemez kılar | P3-R |
| 3 | Native commit reddinin tespit edilememesi | RM-003 | ADR-002'nin "doğrulanmış ret" iddiası buna bağlı | P2b |
| 4 | Atomik yayın / iptal / zaman aşımı yarışı | RM-006 | Uygulanmadı, test edilmedi; G4'ün içinde geliştirilecek ilk iş | G4 sonrası ilk ürün dilimi |
| 5 | Atama öncesi çökme | RM-004, SR03-06 | `JOB_LIST` ile yapısal olarak kapatılabilir, ucuz | P3-R |
| 6 | Mutex özyinelemesi ve iş parçacığı bağımlılığı | RM-005, SR03-07 | Ürün Host'unda kalıcı kilit üretebilir | P3-R |
| 7 | T3 örtük değişmezi | RM-013, SR03-09 | Gelecekte sessiz semantik kayma | T3 ürün PR'ı |
| 8 | Yayın yolunun atlanması (issuer) | RM-008 | PR #153 sınırlı; kütüphane tarafı henüz yok | Kütüphane issuer testi |

---

## 7. G4 kararı

### **G4: HOLD**

**Gerekçe:** G4, sınır uygulayan ürün kodunun başlangıcıdır. Bugün (a) GC limiti gerçek Worker verisi olmadan seçilemez, (b) prototip kütüphane ADR-001 metriğini ölçemeyecek şekilde tasarlanmış, (c) native ret tespiti ölçülmedi, (d) ADR'ler birleştirilmiş ve kabul edilmiş değil. Bunlardan herhangi biri eksikken sınır uygulayan kod yazmak, yeniden yazım riskini yüksek tutar.

**Fark:** Önceki HOLD "fizibilite bilinmiyor" idi. Bu HOLD "fizibilite büyük ölçüde gösterildi; beş somut iş kaldı" anlamına geliyor. Çıkış listesi:

| # | Çıkış koşulu | Kanıt |
|---|---|---|
| E1 | P2-R: gerçek Worker R03 (sınırsız / Job512 varsayılan / Job512 açık), etkin GC değeri kaydıyla; ardından Owner GC kararı (O10) | CI run + JSON, exact SHA |
| E2 | P3-R: tutamaç sahipliği + çıkış sonrası resident (zorla çıkış dahil), `JOB_LIST` ile oluşturma, mutex düzeltmesi | CI run + JSON |
| E3 | P2b: native commit reddi ve `PeakJobMemoryUsed` eşiği | CI run + JSON |
| E4 | PR #153 merge; PR #154 düzeltmelerle merge; T3 ürün PR'ı §5.3'e göre merge | Exact-SHA CI, main'de |
| E5 | ADR001–004 birleştirilmiş R01 metinleri ve VM01-R02 tek tablo; Owner kabul kaydı | Repo readback |

E1–E5 tamamlanınca G4 **yalnız readback ile CONDITIONAL**'a geçebilir; yeni bir tam Senior turu gerekmez. CONDITIONAL'ın ilk ürün dilimi RM-006 (atomik yayın) olmalı.

---

## 8. İzin verilen ve engellenen geliştirmeler, Owner kararları

### 8.1 İzin verilenler (şimdi)

| İş | Sınıf | Sınır |
|---|---|---|
| PR #153 merge | Ürün (yalnız test) | CI teyidiyle |
| PR #154 üç düzeltme + merge | Ürün (küçük) | Delta incelemesi |
| T3 ürün PR'ı (§5.3) | Ürün (küçük) | Merge Owner D01-R01'e bağlı |
| P2-R, P2b, P3-R deneyleri | Deney, ürün dışı | Ayrı `experiment/` dalları, ürün çıktısı yok |
| Ölçüm amaçlı enstrümantasyon: Host'ta Worker tutamacını tutup çıkış sonrası resident/commit tepesini **yalnız kaydetmek** | Ürün (G3 ölçüm) | Limit yok, karar yok, sonuç değişmez; job'a atama ve kill-on-close dahil değil |
| ADR/VM birleştirme belgeleri | Doküman | — |
| İnceleme talebi ve bu raporun hash'leriyle arşivlenmesi | Doküman | N07 |

### 8.2 Engellenenler

- Job bellek limiti, GC limiti veya kill-on-close'u ürün Worker'ına uygulayan her kod (G4 sonrası).
- Ürün kütüphanesi / yeni ürün projesi oluşturulması (E2 ve O9 öncesi).
- Süreç dışı supervisor, IPC kanalı (O9 kabul edilirse kalıcı olarak kapsam dışı).
- PR #147 ve #155'in merge edilmesi; #155'ten doğrudan ürün PR'ı türetilmesi.
- Değerlendirici eşiklerinin veya limitlerin değiştirilmesi; otomatik limit artışı.
- Yeni format, nötr fixture (VM-027).
- M2 ve production kabul iddiası.

### 8.3 Gerekli Owner kararları

| # | Karar | Önerim |
|---|---|---|
| O7 | G1: eksik ilk rev8 | "Belgelenmiş boşlukla kapandı" kabul edilsin; re-review §3 içeriği taşıyor. Alternatif: dışa aktarım alınıp arşivlensin. |
| O8 | D01-R01: T3'ün +%37,42 allocation takası | Eşli A/T3 ölçümünden **sonra** karar verilsin. Ön önerim: P2-R, R03'ün GC sınırına yakın olduğunu doğrularsa kabul (tepe, sınırlı heap'te belirleyici). |
| O9 | Supervisor yapısı kesinleşsin | Süreç içi netstandard2.0 kütüphane kesin; süreç dışı seçenek kapsam dışı. |
| O10 | GC limiti karar kuralı | Değer = job sınırı − P2-R'de ölçülen GC dışı commit − güvenlik payı; runtimeconfig ile sabit; ortam değişkenleri temizlenir. Sayısal değer P2-R'den sonra. |
| O11 | VM-027 ertelemesi | Kabul. |
| O12 | Asgari işletim sistemi | `PROC_THREAD_ATTRIBUTE_JOB_LIST` için Windows 10+ asgari kabul edilsin (P3-R doğrularsa). |

---

## 9. Bulgu dizini (SR03)

| ID | Önem | Konu | Kaynak | Bağlı |
|---|---|---|---|---|
| SR03-01 | Yüksek | Kütüphane süreç tutamacını kapatıyor; resident okunamaz | Lease.cs `Start` / 136c3e9 | N01, N05, RM-002 |
| SR03-02 | Kritik | R03 ~381 MiB, varsayılan GC sınırı 384 MiB | A01 + P2 JSON | N02, RM-015 |
| SR03-03 | Orta | Region host kaynak yolu testsiz | 1d69d26 | N03 |
| SR03-04 | Orta | StepHeaderReader filtreleri pin'siz ve testsiz | 1d69d26 | N03 |
| SR03-05a | Düşük | Çıkış kodu kayıtları iki yerde | 1d69d26 | N03 |
| SR03-05b | Bilgi | 21 kodu pratikte ulaşılamaz | 1d69d26 | N03 |
| SR03-05c | Bilgi | Bellek mesajı job sınırıyla yanıltıcı olacak | 1d69d26 | C1 |
| SR03-06 | Orta | Atama öncesi boşluk `JOB_LIST` ile kapatılabilir | 136c3e9 | N04, RM-004 |
| SR03-07 | Orta | Mutex özyinelemeli / iş parçacığına bağlı | 136c3e9 | N04, RM-005 |
| SR03-08 | Düşük | RECOVERY_PENDING çıkış yolu yok | 136c3e9 | N04 |
| SR03-09 | Orta | T3 retained küme değişmezi örtük | cbb4cbb | T3, RM-013 |
| SR03-10 | Orta | T3 dalı eski tabanda, deney altyapısı taşıyor | cbb4cbb | T3 |

## NOT VERIFIED

- PR #147, #152–#155'in GitHub durumu (draft/open) ve check-run sonuçları.
- CI artefakt ZIP içerikleri (P1–P3, MS05A, T3); yalnız repodaki log alıntıları okundu.
- Kill-on-close ile sonlandırılan süreçlerin 0 çıkış kodu (P3 log alıntısı; yeniden koşturulmadı).
- `PROC_THREAD_ATTRIBUTE_JOB_LIST` davranışı MPC üzerinde (belgeye dayalı öneri; P3-R test edecek).
- Fiziksel ve private20 yürütmesi: yok.
