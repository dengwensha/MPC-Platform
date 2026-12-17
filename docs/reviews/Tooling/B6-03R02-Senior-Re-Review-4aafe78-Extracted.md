# Senior Re-Review — supplied report text archive

Source: MPC-B6-03R02 Senior Re-Review — Kanıt kurtarma ve C1–C4 paketi (4aafe78).docx, 17 December 2026. Extracted text representation; not original DOCX bytes. Page markers retained. No edits to extracted text. Original retained by Owner.

<PARSED TEXT FOR PAGE: 1 / 10>

MPC-B6-03R02 Senior Re-Review — Kanıt
kurtarma ve C1–C4 paketi (4aafe78)
Dec 17, 2026 · @ilkay


1. Özet ve kararlar
İncelenen: docs/B6-03R01-evidence-recovery branch’i, 4aafe78 (A08 inceleme talebi) ve sabitlenmiş
10 belgelik taban 0295d78. Yüklenen zip, bu commit’teki deponun tamamı; inceleme belgeleri
docs/reviews/Tooling/ altında. Ürün tabanı main = 3dc2707. Kod değişikliği, commit, PR veya merge
yapılmadı.

Ana tespit: Bu paket, ilk raporun istediğini büyük ölçüde yaptı. Kayıp kaynaklar dürüstçe kayda geçti.
52/44/11 sayıları payda olarak bırakıldı. Dört tasarım boşluğu numaralı ADR’lere dönüştü. 45 senaryo 29
test ailesine birebir eşlendi; bunu kendim yeniden saydım. Altı aşamalı bir kapı ve risk kaydı kuruldu.
Tasarımlar, ilk raporda önerdiğimden daha sıkı; F-06’da benim önerimden daha iyi bir yerleşim seçildi.

Kalan sorunlar artık belge sorunu değil, mühendislik sorunu. En önemlileri:

    •   Bellek kabul metriği çıkıştan sonra ölçülemeyebilir (N-01).
    •   Job Object limiti .NET GC’nin davranışını kendiliğinden değiştirir (N-02).
    •   Bugünkü kod bellek tükenmesini “STEP okuma hatası” olarak raporluyor (N-03).
    •   Süreç dışı supervisor gereğinden büyük bir güven yüzeyi açıyor (N-05).

 Alan (A08 listesi)        Karar                   Kısa gerekçe

 Belgeler: inceleme        PASS                    SHA, blob ve diff doğrulandı; kaynak boşlukları
 girdisi olarak                                    açıkça yazılı.

 Belgeler: kapanış         CONDITIONAL             Yeni taban (MD01) Owner tarafından açıkça kabul
 tabanı olarak                                     edilirse yeterli. Özgün izlenebilirlik geri gelmedi,
                                                   gelmiş gibi de sunulmuyor.

 C1 bellek bütçesi         CONDITIONAL             Çift metrik doğru fikir. Ancak resident tepenin çıkış
                                                   sonrası gözlenebilirliği ve GC etkileşimi çözülmeli
                                                   (N-01, N-02).

 C2 kaynak hatası          CONDITIONAL             Sözleşme sağlam. Fizibilite engelinin somut bir
                                                   çözümü var (N-03).

 C3 capture yaşam          CONDITIONAL             Doğru. Kill-on-close birincil mekanizma yapılırsa
 döngüsü                                           çökme kurtarma çok basitleşir (N-04).

 C4 Integrity Gate         CONDITIONAL             Yetki ayrımı doğru. Süreç dışı supervisor yerine önce
                                                   süreç içi kütüphane denenmeli (N-05).

 FMT / yalnız STEP         PASS                    OD02 kapsamı doğru kilitliyor; ek soyutlama yasak.

 VM yeterliliği            CONDITIONAL             45/45 eşleme doğru; üç anlamsal boşluk var (N-06).


                                                                                                       1 / 10

<PARSED TEXT FOR PAGE: 2 / 10>

Alan (A08 listesi)      Karar                  Kısa gerekçe

GC/RM                   CONDITIONAL            Yapı iyi; N-02/N-03 için risk satırları eksik.

G3 sınırlı iş           PASS (kapsamla)        Mimari testler ve yalnız ölçen enstrümantasyon
                                               başlayabilir. Prototipler Owner izni ister.

G4 ürün uygulaması      HOLD                   C1–C4 kabulü ve fizibilite kanıtı yok.
girişi

G5 fiziksel             HOLD / NOT RUN         0 test çalıştı.

G6 / M2 / Production    NO-GO                  —


2. Doğrulama tabanı ve eksik doküman tespiti
Kontrol                         Sonuç                                        Durum

Zip ↔ git                       Zip içeriği git archive 4aafe78 ile          Doğrulanmış
                                birebir aynı (diff -r farkı yok).

Branch                          origin/docs/B6-03R01-evidence-               Doğrulanmış
                                recovery = 4aafe78. main’e göre 11
                                commit önde, 0 geride. PR yok.

Yalnız doküman                  3dc2707..4aafe78 arasında docs/              Doğrulanmış
                                dışında değişen dosya yok. 11 yeni
                                Markdown, 429 satır.

A08 blob tablosu                10 belgenin hepsinin blob SHA’sı             Doğrulanmış (10/10)
                                0295d78 ile eşleşiyor.

Kaynak kod alıntıları           ADR’lerde anılan 14 kaynak dosyanın          Doğrulanmış (14/14)
                                blob SHA’sı 3dc2707 ile eşleşiyor.

VM eşlemesi                     ADR’lerde ve OD01’de tanımlı 45 taslak       Doğrulanmış
                                ID var. Matristeki toplam 45, tekil 45;
                                eksik 0, fazla 0, tekrar 0.

GC/RM çapraz referansları       Anılan tüm VM numaraları (001–029)           Doğrulanmış
                                mevcut. 6 kritik risk sayısı doğru.

CI                              4aafe78 üzerinde check-run yok. Yalnız       Doğrulanmış
                                doküman olduğu için beklenen; ama CI
                                kanıtı da yok.

PR #147                         Açık, draft, 6e560cd.                        Doğrulanmış




                                                                                                   2 / 10

<PARSED TEXT FOR PAGE: 3 / 10>

Eksik doküman: ilk raporun yalnız 1–2. bölümleri iletilmiş
Yüklenen MPC-B6-03_Senior_Review_Raporu…docx yalnız 1. ve 2. bölümleri içeriyor. 3–7. bölümler
yok: F-01..F-10 bulgu ayrıntıları, SR-A tablosu, Owner kararları ve kontrol listesi. Canlı doküman tam (rev
8, 7 bölüm). Dışa aktarım büyük olasılıkla doküman dolarken alınmış.

Etkisi: Paket “F01–F07 tam ayrıntı verilmedi” diyor ve yalnız F01–F07’yi izliyor. F-08, F-09 ve F-10
yazarlara hiç ulaşmamış. Buna rağmen F-08 ve F-09’un içeriği ADR’lerde kendiliğinden karşılanmış (bkz.
§3).

Düzeltme: Tam rapor docx olarak yeniden iletildi. Paketin MD01 tablosundaki “Supplied Senior report /
full F01–F07 detail” satırı bununla kapatılabilir. Raporun kendisi repoya eklenirse G1’in “Senior source
attachment not published” koşulu da kapanır.

T6: SR02 §45–49 metni
SR02 Claude Doc’u dışa aktarıldı. Sonuç: §45 B6 ara değerlendirmesi (startup artışı yorumu, takas önerisi,
“mikro optimizasyonu durdur”). §46–§49 ise CNC incelemeleridir (hareket paketi, PR #149, PR #150) ve
B6 içermez. Aranan B6 içeriği §40–§45 ile §50–§52’dedir. Bu bölümler değiştirilmeden tek bir Markdown
dosyasına çıkarıldı: SR02-B6-bolumleri-40-45-50-52.md, SHA-256 6dc0663b…f29b64a. Repoya alınırsa
T6 kaynakla kapanır.

Bu dosyadan iki önemli bilgi çıkıyor:

      1. §44’teki tarihsel tepe ölçütü “süreç tepesi” (peak working set) üzerinedir. ADR-001’in resident
         kabul ölçütünü korumasının dayanağı doğrudur.
      2. §45’in tavsiyesi “tepe ≤ 410 MiB sağlandıktan sonra yeni bellek turu açılmasın; gerçek Worker
         ölçümü ve sınır zorlamaya geçilsin” idi. Bu paket tam o yöne gidiyor.


3. Önceki bulguların durumu (F-01..F-10)
 ID                      Önceki önem       Bu paketteki karşılık                            Yeni durum

 F-01 İzlenebilirlik     Kritik            MD01 kaybı kayda geçiriyor ve yeni ID            Yüksek →
                                           şeması öneriyor (B6-ADR/VM/GC-R01).              Owner
                                           Özgün izlenebilirlik geri gelmedi, gelmiş gibi   kabulüyle
                                           de sunulmuyor.                                   kapanır. Koşul:
                                                                                            MD01 “new
                                                                                            baseline
                                                                                            transition”
                                                                                            Owner
                                                                                            tarafından
                                                                                            açıkça kabul
                                                                                            edilsin.

 F-02 Sayıların          Yüksek            52/44/11 payda olarak yasaklandı, yalnız         Kapanabilir
 taşınması                                 tarihsel not. Önerdiğim “yeniden temel           (F-01 ile aynı
                                           alma” yolu seçildi.                              koşul)

 F-03 Metrik             Yüksek            ADR-001: resident kabul + commit sınırı,         Tasarım var;
                                           ikisi bağımsız; 410 hedef ayrı.                  N-01, N-02 açık


                                                                                                             3 / 10

<PARSED TEXT FOR PAGE: 4 / 10>

 ID                       Önceki önem        Bu paketteki karşılık                            Yeni durum

 F-04 Aşım                Yüksek             ADR-002: tipli sonuçlar, kısmi sonuç yok,        Tasarım var;
 sözleşmesi                                  yeniden deneme yok, değişmez terminal            fizibilite N-03
                                             karar. Önerimden daha kapsamlı.                  ile çözülebilir

 F-05 Capture             Orta               ADR-003: istasyon/kullanıcı kapsamı, Busy        Tasarım var;
 kapsamı                                     reddi, kuyruk yok.                               mekanizma
                                             WorkerTerminationUnconfirmed ile                 açık (N-04)
                                             önerdiğim “sonlandırma doğrulanmadan
                                             kilit bırakılmaz” kuralı benimsenmiş.

 F-06 Gate yerleşimi      Orta               ADR-004: alan uygunluğu Worker içinde            Tasarım var;
                                             Application’da; nihai yayın yetkisi Worker       N-05 açık
                                             dışında.

 F-07 Bayat kriterler     Orta               ER01’de §44 sınırları güncel yazılmış, D02       T6 bu raporla
 / T6                                        işlenmiş. T6 açık.                               kaynak
                                                                                              sağlandı (§2)

 F-08                     Orta               Yazara ulaşmadı. Yine de ADR-004                 Karşılanmış
 “MPC.Runtime”                               “mantıksal Runtime, proje oluşturma onayı
 adı                                         yok” diyor; VM-020 mimari testi var.

 F-09 Job Object          Düşük              Yazara ulaşmadı. Yine de VM-004 (iç içe job,     Karşılanmış
 deneyi                                      kaçış) ve VM-026 (desteklenmeyen
                                             platform) karşılıyor.

 F-10 İç                  Düşük              R00 belgeleri yerini yeni setlere bıraktı.       Geçersiz
 tutarsızlıklar                                                                               (superseded)

 T3 Sözlük                —                  RM-013 ve G4 önkoşulu olarak izleniyor.          Açık, doğru
 mutasyonu                                                                                    izleniyor

F-06’da görüş düzeltmesi: İlk raporda “Gate tek yerde ve Worker tarafında olsun” önermiştim.
ADR-004’ün ayrımı daha doğru. Worker kendi bellek uyumunu kendisi tasdik edemez; kaynak kanıtı
ancak dışarıdan gelir. Alan kararı Worker’da, yayın yetkisi dışarıda olmalı. Önerimi bu yönde geri
çekiyorum.


4. Yeni bulgular (N-01..N-08)
 ID       Önem          Konu                                                      Engellediği kapı

 N-01     Yüksek        Resident ömür boyu tepe, çıkıştan sonra güvenilir         G4
                        okunamayabilir

 N-02     Yüksek        Job bellek limiti .NET GC heap sınırını kendiliğinden     G4, G5
                        %75’e çeker

 N-03     Yüksek        Bugünkü catch-all blokları bellek tükenmesini STEP        G4
                        hatasına çeviriyor


                                                                                                             4 / 10

<PARSED TEXT FOR PAGE: 5 / 10>

ID        Önem        Konu                                                     Engellediği kapı

N-04      Orta        Kill-on-close “aday” değil, birincil mekanizma olmalı    G4

N-05      Orta        Süreç dışı supervisor gereksiz IPC/güven yüzeyi          G2, G4
                      açıyor

N-06      Orta        VM matrisinde üç anlamsal boşluk ve ad çakışmaları       G2

N-07      Orta        Paket sabitlenmiş bir PR’a bağlı değil; Senior raporu    G1
                      repoda yok

N-08      Düşük       Kapsamın STEP-only tek tüketiciye göre büyüklüğü         —


N-01 — Yüksek — Resident tepe çıkıştan sonra okunabilecek mi?
     •   Kaynak: ADR-001 karar 1 (“launch through confirmed exit”); VM-002, VM-006.
     •   Gözlem:
              o Windows job nesnesi çıkıştan sonra yalnız commit tepesi verir.
                   PeakProcessMemoryUsed alanı, job ile ilişkilendirilmiş herhangi bir sürecin ulaştığı
                   tepeyi tutar (süreç çıkmış olsa bile).
              o Job düzeyinde working set tepesi alanı yok.
              o Process.PeakWorkingSet64 canlı süreç ister. Worker’ın kendi raporlaması da
                   serileştirme ve kapanışı kapsayamaz.
     •   Risk: Resident tepe ancak şu yolla çıkış sonrası okunabilir: supervisor süreç tutamacını açık tutar
         ve çıkıştan sonra GetProcessMemoryInfo çağırır. Bu yolun çalıştığı doğrulanmadı (NOT
         VERIFIED). Çalışmazsa ADR-001’in tanımladığı kabul ölçütü hiç ölçülemez; ADR-001 kuralı gereği
         kabul de hiç verilemez.
     •   Düzeltme: VM-002’nin ilk adımı bu olsun: küçük bir Windows deneyi (tutamacı açık tut, süreç
         çıksın, PeakWorkingSetSize okunsun, canlı örnekleme ile karşılaştırılsın). Başarısız olursa,
         Owner’a önceden yazılı bir alternatif sunulsun: commit tepesi ( PeakProcessMemoryUsed)
         birincil kabul metriği, working set yalnız raporlanan metrik. Bu durumda tarihsel 512/410
         rakamları commit metriğiyle yeniden baz çizgisi alınmadan taşınamaz.
     •   Kapanış: Deney sonucu ve seçilen metrik ADR-001 R01’de.

N-02 — Yüksek — Job limiti GC’yi kendiliğinden değiştirir
     •   Kaynak: ADR-001 karar 2 ve 4; RM-012, RM-015.
     •   Gözlem (belgelenmiş davranış):
             o .NET, bellek limiti olan bir ortamda ve açık bir ayar yoksa GC heap sınırını 20 MB ile
                limitin %75’inden büyüğü olarak ayarlar.
             o Windows’ta bu ortam job nesnesidir. GC job limitlerini yalnız CLR yüklenirken okur; bu
                yüzden süreç CREATE_SUSPENDED ile başlatılır.
             o Yani 512 MiB commit sınırı, yönetilen heap’i açık bir ayar olmadan yaklaşık 384 MiB’de
                sınırlar.
     •   Etki:
             o (a) B6-02 ölçümleri sınırsız GC ile alındı; sınırlı Worker’da GC daha sık çalışır, süre ve tepe
                değişir. Tarihsel sayılar doğrudan taşınamaz.
             o (b) Yönetilen OutOfMemoryException, job limiti dolmadan, yaklaşık 384 MiB’de
                gelebilir. C2’nin “commit reddi” senaryosu bunu kapsamıyor.


                                                                                                         5 / 10

<PARSED TEXT FOR PAGE: 6 / 10>

          o   (c) Olumlu yan: ADR-001’in “suspended başlat, ata, devam ettir” adımı bir seçenek değil,
              zorunluluk. Aksi halde GC limiti hiç görmez.
  •   Düzeltme: ADR-001’e açık bir karar eklensin: GCHeapHardLimit bilinçli olarak ayarlansın veya
      varsayılan %75 kabul edilsin. Her iki durumda da bu ayar ölçüm kaydına yazılsın.
  •   Kapanış: Karar ADR’de. VM-005 aynı korpusu limitli ve limitsiz çalıştırarak farkı raporlasın.

N-03 — Yüksek — OOM bugün “STEP okunamadı” olarak raporlanıyor
  •   Kaynak (Doğrulanmış, 3dc2707): Şu catch-all blokları tüm istisnaları, OutOfMemoryException
      dahil, sıradan alan hatasına çeviriyor:
         o src/MPC.Application/Step/StepImportApplicationService.cs:73 → “STEP import failed
                unexpectedly”
         o src/MPC.Connectors.Step/Readers/StepDataEntityReader.cs:85 →
              STEP_FILE_READ_FAILED
          o   src/MPC.Connectors.Step/Readers/StepHeaderReader.cs:52 →
              STEP_FILE_READ_FAILED
          o   src/MPC.Connectors.Step/Readers/StepHeaderReader.cs:126 →
              STEP_HEADER_PARSE_FAILED
  •   Gözlem: Bugün bu durum başarı üretmiyor; sonuç başarısız. Ama bellek reddi, kullanıcıya ve
      kanıta “dosya bozuk” olarak yansıyor. ADR-002’nin ResourceLimitExceeded /
      ResourceObservationFailed ayırımı bu kodla yapılamaz.
  •   Ek (Düşük): StepHeaderReader.cs:126 tanılamaya exception.Message koyuyor. Bu,
      ADR-002/003’ün temizlenmiş tanılama kuralıyla çelişiyor.
  •   Düzeltme: RM-003 için somut ve yanlışlanabilir bir kehanet (oracle) öneriyorum:
          o (1) Bu bloklardan OutOfMemoryException ve InsufficientExecutionStackException
              dışlansın (when (e is not OutOfMemoryException …)), ya da Worker üst düzeyinde
              bunlar Environment.FailFast ile sabit bir çıkış koduna çevrilsin.
          o (2) Supervisor ayrıca PeakProcessMemoryUsed’ın limite yakınlığını ikinci, bağımsız
              sinyal olarak kullansın.
          o İki sinyalden biri varsa sonuç reddedilir. Böylece “yakalanan ret + exit 0” yolu kod
              düzeyinde kapanır. Bu, G3 içinde ayrı ve küçük bir ürün PR’ı olur; T3 gibi ayrı incelenir.
  •   Kapanış: VM-003 ve VM-007’ye “yönetilen OOM” ve “native commit reddi” vakaları ayrı ayrı
      eklensin.

N-04 — Orta — Kill-on-close birincil mekanizma olmalı
  •   Kaynak: ADR-003 “Kill-on-close candidate, not proof”; RM-005, RM-007; VM-017.
  •   Gözlem: JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE, job’a ait son tutamaç kapanınca tüm
      süreçlerin sonlandırılmasını sağlayan belgelenmiş bir İşletim Sistemi davranışı. Supervisor
      çökerse tutamaç kapanır, Worker ağacı ölür.
  •   Etki: ADR-003’ün en zor problemi (çökme sonrası “önceki yürütme gerçekten bitti mi”, PID
      yeniden kullanımı) büyük ölçüde OS’a devredilebilir. Kalan riskler daralır: tutamaç kopyalanması,
      breakaway bayrakları, iç içe job.
  •   Düzeltme: ADR-003, kill-on-close’u birincil mekanizma olarak adlandırsın. Breakaway bayrakları
      kapalı olsun ve job tutamacı kopyalanmasın. VM-017 bu varsayımları test etsin. “Kanıt” kuralı
      korunsun ama oracle’ı netleşsin: job’da aktif süreç sayısı ( ActiveProcesses) 0.




                                                                                                      6 / 10

<PARSED TEXT FOR PAGE: 7 / 10>

N-05 — Orta — Önce süreç içi supervisor kütüphanesi denensin
    •   Kaynak: ADR-004 madde 3–4; VM-021, VM-025; RM-009.
    •   Gözlem: Önerilen yapıda üç süreç var: Host (net48) → net8 supervisor → Worker. Bu, yeni bir
        IPC kanalı, eş kimliği, ACL, replay koruması ve sürümleme gerektiriyor. Paketin kendi tehdit
        kapsamı “işbirlikçi, desteklenen istemciler” ile sınırlı.
    •   Alternatif: netstandard2.0 bir supervisor kütüphanesi. Host (net48) ve bağımsız istemci (net8)
        bunu süreç içinde kullanır.
            o Job Object P/Invoke her iki çalışma ortamında da çalışır.
            o Aynı kod, aynı semantik demektir; ADR-004’ün “supervisor’ı her istemciye kopyalama”
                endişesi ortak kütüphane için geçerli değil.
            o İstemciler arası tek capture kuralı isimli mutex ile korunur.
            o Kill-on-close (N-04) host çökerse Worker’ı öldürür.
            o Bu seçimle VM-021, VM-025 ve RM-009 büyük ölçüde ortadan kalkar.
    •   Bedeli: Yayın yetkisi istemci sürecinde yaşar. Belirtilen tehdit modelinde bu bir kayıp değil;
        düşman yerel kullanıcı zaten kapsam dışı.
    •   Düzeltme: ADR-004 bu seçeneği varsayılan yapsın. Süreç dışı supervisor, yalnız kütüphanenin
        yetmediği somut bir gereksinim gösterilirse seçilsin. Karar kısa bir spike ile verilsin.

N-06 — Orta — VM matrisindeki boşluklar
    •   Doğrulanmış: 45 taslak ID’nin 29 aileye eşlenmesi sayısal olarak doğru.
    •   Anlamsal boşluklar:
             o (1) GC/job etkileşimi (N-02) için test yok.
             o (2) OOM sınıflandırması (N-03) için test yok.
             o (3) Tarihsel karşılaştırılabilirlik için test yok: aynı korpus, aynı makine, in-process probe
                 ve gerçek Worker yan yana.
             o (4) “Her capture için taze Worker” kuralı her istekte süreç başlatma ve JIT maliyeti ekler.
                 İlk çağrı ≤ 10 s sınırına etkisi VM-019 içinde açıkça ölçülmeli.
    •   Ad çakışmaları (Düşük): “FMT-01” hem OD01 gereksinimi hem VM ailesi (VM-027). “C1” üç ayrı
        şey: B6-C1 bellek, alan C1 sahiplik, CNC C1. Belgeler ayrımı yazıyor, ama okurken hata üretir. VM
        aile adı FMTV-01 gibi farklı bir önekle değiştirilsin.

N-07 — Orta — Paket sabit bir PR’a bağlı değil
    •   Gözlem: Branch’te PR yok; 4aafe78 üzerinde CI yok. A08 0295d78’i sabitliyor ve blob’lar doğru.
        Ancak branch zorla güncellenirse inceleme tabanı sessizce kaybolabilir. Senior raporu repoda
        değil; yüklenen kopyası eksikti (§2).
    •   Düzeltme: Yalnız doküman içeren bir draft PR açılsın (merge değil). Tam Senior raporu ve SR02
        B6 bölümleri docs/reviews/Tooling/ altına hash’leriyle eklensin.
    •   Kapanış: G1 için readback + draft PR bağlantısı.

N-08 — Düşük — Kapsam orantısı
Yalnız STEP, tek tüketici ve tek capture için 29 test ailesi, 16 risk ve 6 kapı var. Her biri gerekçeli; ama
toplamı, §45’te uyardığım “değer teslimi gecikiyor” riskini yeniden üretiyor. N-05 kabul edilirse 2–3 aile
ve 1 risk düşer. VM-027 (nötr fixture) STEP-only kapsamda gereksiz; ihtiyaç gösterilmedikçe çıkarılsın.




                                                                                                         7 / 10

<PARSED TEXT FOR PAGE: 8 / 10>

5. İzinli işler, prototipler, yasaklar ve mikro sprintler
Sınıf            İş                      Kapsam ve kanıt                                 Durum

Şimdi            Mimari koruma           net8 projelerinde SolidWorks.Interop.* ve       İzinli
başlayabilir     testi (VM-020)          MPC.Host.* referansı yok; host yalnız
(G3)                                     MPC.Contracts’a bağlı; döngü yok. Davranış
                                         değişmez. Kanıt: CI yeşil.

Şimdi            Issuer koruma testi     InventoryDecision/TargetDecision                İzinli
başlayabilir     (VM-023)                kurucuları private; yeni public/friend üretim
(G3)                                     yolu yok (yansıma ile tarama).

Şimdi            Yalnız ölçen            Host, Worker’ın commit ve working set           İzinli
başlayabilir     enstrümantasyon         tepesini kaydeder. Limit yok, karar yok,
(G3)             (VM-002 ön adımı)       sonuç değişmez.

Owner izni       P1: Metrik              Windows’ta tutamaç açık, çıkış sonrası          Öneriliyor
ister            gözlenebilirlik         PeakWorkingSetSize ve
                 deneyi (N-01)           PeakProcessMemoryUsed. Tek dosyalık
                                         araç, ürün dışı.

Owner izni       P2: Job + GC            Suspended başlatma, 512 MiB job, R03            Öneriliyor
ister            etkileşim deneyi        dosyası. GC sınırı, OOM tipi, süre ve tepe
                 (N-02)                  kaydı.

Owner izni       P3: Kill-on-close ve    netstandard2.0 kütüphane, net48 ve net8         Öneriliyor
ister            mutex spike’ı           istemciden çağrı. Host öldürülünce Worker
                 (N-04, N-05)            ağacının öldüğü gösterilsin.

Ayrı ürün PR’ı   OOM catch-all           Catch-all bloklarından OOM dışlansın; sabit     Owner kararı
                 düzeltmesi (N-03)       çıkış kodu; exception.Message temizlensin.
                                         Küçük, bağımsız incelenir.

Yasak            Limit uygulayan         C1–C4 kabulü ve P1–P3 sonuçları olmadan.        Yasak
                 ürün kodu

Yasak            PR #147 merge;          —                                               Yasak
                 yeni format; yeni
                 ürün projesi;
                 otomatik limit artışı


Önerilen mikro sprintler (sıralı, tarih tahmini yok)
   1. MS-1 Kapanış evrakı:
         o Owner, MD01 yeni tabanını kabul eder (F-01/F-02).
         o Tam Senior raporu ve SR02 B6 bölümleri repoya eklenir (T6, N-07).
         o Draft PR açılır.
         o Durma koşulu: Owner kabul etmezse kurtarma aramasına dönülür, tasarım durur.
   2. MS-2 G3 testleri: VM-020 ve VM-023 CI’da yeşil. Durma koşulu: test mevcut bir ihlal bulursa
      önce o düzeltilir.


                                                                                                      8 / 10

<PARSED TEXT FOR PAGE: 9 / 10>

     3. MS-3 Fizibilite (P1, P2): Sonuçlar ADR-001’e işlenir. Durma koşulu: resident tepe okunamazsa ve
        Owner commit metriğini reddederse C1 yeniden tasarlanır.
     4. MS-4 Yapı spike’ı (P3): ADR-003/004 R01. Durma koşulu: kütüphane net48’de job atayamazsa
        süreç dışı seçeneğe geçilir.
     5. MS-5 N-03 ürün PR’ı ve T3 ürün PR’ı: İkisi de ayrı incelenir.
     6. MS-6 G4 kapı incelemesi: C1–C4 R01 + P1–P3 kanıtları + MS-5. Ardından sınır uygulayan kod
        başlar.

Fiziksel doğrulama (G5, 16 GB makine) MS-6’dan sonra gelir. P2 ise mevcut makinede yapılabilir; tek
dosya yeterli.


6. Owner kararları ve kapanış kriterleri
 #        Karar                                    Önerim

 O1       MD01 yeni tabanı (B6-ADR/VM/GC-          Evet. Özgün 52/44/11 yalnız tarihsel not olarak
          R01) kabul mü?                           kalsın.

 O2       C1 kabul metriği                         Resident korunsun, eğer P1 çıkış sonrası
                                                   okunabildiğini gösterirse. Gösteremezse commit
                                                   tepesi birincil olsun.

 O3       GCHeapHardLimit                          Açıkça ayarlansın; değer P2 sonucuna göre
                                                   belirlensin.

 O4       Supervisor yapısı                        Varsayılan süreç içi netstandard2.0 kütüphane.
                                                   Süreç dışı yalnız kanıtlanmış ihtiyaçla.

 O5       N-03 OOM düzeltmesi ayrı ürün PR’ı       Evet. Küçük, bağımsız ve C2’nin önkoşulu.
          olarak açılsın mı?

 O6       P1–P3 prototip izni                      Ver; ürün çıktısı üretmesinler.


Yeniden inceleme için kapanış listesi
      ☐ O1 kaydı repoda; tam Senior raporu ve SR02 B6 bölümleri hash’leriyle repoda; draft PR açık.
      ☐ ADR-001 R01: P1/P2 sonuçları, seçilen metrik, GC kararı.
      ☐ ADR-002 R01: OOM/commit ayrımı ve iki sinyalli oracle.
      ☐ ADR-003 R01: kill-on-close birincil; breakaway kapalı; ActiveProcesses = 0 oracle’ı.
      ☐ ADR-004 R01: kütüphane ve süreç dışı kararı, P3 kanıtıyla.
      ☐ VM01-R02: N-06’daki dört boşluk eklendi; ad çakışmaları giderildi; VM-027 kararı.
      ☐ RM01-R01: GC etkileşimi ve OOM sınıflandırması risk satırları.
      ☐ VM-020 ve VM-023 CI’da yeşil, exact SHA ile.

NOT VERIFIED
     •   Owner onay izleri (OD01/OD02 alıntıları yazar beyanı).
     •   GetProcessMemoryInfo’nun çıkış sonrası davranışı (P1 bunu test edecek).
     •   Windows’ta gerçek GC/job davranışı: belgeye dayanıyor, MPC üzerinde ölçülmedi.
     •   Paketin “bounded search” iddiasının kapsamı.

                                                                                                      9 / 10

<PARSED TEXT FOR PAGE: 10 / 10>

  •   Fiziksel ve CI yürütmesi: yok.

Kaynaklar
  •   .NET GC yapılandırması (learn.microsoft.com)
  •   Running with Server GC in a Small Container, Part 0 (job nesnesi ve CREATE_SUSPENDED)
  •   JOBOBJECT_EXTENDED_LIMIT_INFORMATION
  •   JOBOBJECT_BASIC_LIMIT_INFORMATION




                                                                                              10 / 10
