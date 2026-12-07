# AutoCamBrightness — Yapılacaklar

Çalışma kopyası: `D:\Projeler\AutoCamBrightness` (orijinal: OneDrive\Desktop\AutoCamBrightness-main, dokunulmuyor)
Akış: Antigravity kodlar → Claude inceler → kullanıcı en son sonucu inceler. Kolaydan zora sırayla.

## Paket 1 — Basit hata düzeltmeleri (backend) — BİTTİ, incelendi, derlendi (0 hata), kamera deneme ölçümü çalıştı
- [x] 1.1 Beyaz dengesi sabiti 4 → 7 (4 = keskinlik)
- [x] 1.2 Bozuk config.json → `.bak` olarak sakla, varsayılan yaz; Save hatası çökertmesin
- [x] 1.3 Ayar/durum/log dosyaları `%LOCALAPPDATA%\AutoCamBrightness` içine (eski config varsa bir kez taşı)
- [x] 1.4 Parlaklık ayarından sonra gerçek değeri geri okuyup kaydet (yanlış "elle değişti" algısı)
- [x] 1.5 GUI log satırı: parlaklık okunamazsa "-1%" yerine "?"
- [x] 1.6 Varsayılan eğri notları sabit Türkçe → I18n
- [x] 1.7 schtasks: stdout/stderr eşzamanlı oku, 15 sn'de bitmezse süreci sonlandır

## Paket 2 — Sağlamlık (backend)
- [x] 2.1 Kamera okuma döngüsüne toplam süre sınırı (takılırsa pozlama geri yüklenir)
- [x] 2.2 Kamera başka uygulamada kullanılıyorsa periyodik ölçümü atla (görüşme koruması)
- [x] 2.3 GUI ölçümü ile zamanlanmış görev aynı anda kamerayı açmasın (ortak mutex)
- [x] 2.4 config/state yazımı atomik (geçici dosya + değiştir)
- [x] 2.5 Yumuşak geçişte hata olursa en son uygulanan değerden devam (geri sıçrama yok)

## Paket 3 — Yumuşak geçiş (backend + his)
- [x] 3.1 Telefon gibi geçiş: ~1,2 sn, ease-out, %1 adımlar; süre ayarlanabilir
- [x] 3.2 Histerezis: küçük ışık değişiminde parlaklık oynamasın
- [x] 3.3 GUI kaydırıcısı arka planda/kısılmış çalışsın (donma yok)

## Paket 4 — Ölçüm doğruluğu (backend, KALİBRASYON GEREKTİRİR)
- [x] 4.1 Loş ortam: görüntü çok karanlıksa uzun pozlamayla ikinci ölçüm, sonucu pozlama oranıyla ölçekle
- [x] 4.2 Parlak noktaları kırpan ortalama (pencere/lamba tek başına sonucu bozmasın)
- [x] 4.3 RGB32 satır sırası kontrolü (MF_MT_DEFAULT_STRIDE işareti) — üst bölge gerçekten üst mü

## Paket 5 — Arayüz sadeleştirme (frontend)
- [x] 5.1 Ana ekran: "Şimdi Ayarla", Otomatik Açık/Kapalı, min–max parlaklık
- [x] 5.2 "Bu parlaklığı beğendim" düğmesi: ölç + eğriye nokta ekle (öğrenen kalibrasyon)
- [x] 5.3 Teknik ayarlar "Gelişmiş" altına
- [x] 5.4 schtasks çağrıları UI thread'inden çıkar

## Paket 6 — Hata: Min %0 yapılsa da karanlıkta %10 — kod bitti, derlendi; çalıştırma testi Akıllı Uygulama Denetimi yüzünden yapılamadı
- [x] 6.1 Min–Maks değişince eğrinin uç noktaları da değişsin

## Paket 7 — Kolay kullanım — BİTTİ
- [x] 7.1 Eğri yerine 3 basit sürgü: "Karanlıkta", "Aydınlıkta", "Duyarlılık" (eğri Gelişmiş'e)
- [x] 7.2 Sürgüyü oynatırken ekran o parlaklığı anında göstersin (canlı önizleme), bırakınca geri dönsün
- [x] 7.3 Otomatik öğrenme: otomatik ayardan sonra elle değiştirirsen "Bunu hatırlayayım mı?" bildirimi
- [x] 7.5 Tam ekranda yerleşim: içerik en fazla ~1100 px genişlikte ortalansın, parlaklık kapsülü yüksekliği sınırlı, altta boşluk kalmasın
- [x] 7.4 Tek tık "Varsayılana dön" + her değişiklikte kısa açıklama satırı

## Paket 9 — Kalibrasyon grafiğini elle düzenleme — BİTTİ
- [x] 9.1 Noktaları fareyle sürükle: yukarı-aşağı = parlaklık, sağa-sola = ışık seviyesi (uç noktalar yalnız dikey)
- [x] 9.2 Boş yere çift tık = yeni nokta; sağ tık = sil (uç noktalar hariç)
- [x] 9.3 Sürüklerken ekran o parlaklığı canlı göstersin, bırakınca geri dönsün
- [x] 9.4 "Şu anki ışık" dikey çizgisi + üzerine gelince "~120 lux → %45" ipucu; Geri al (Ctrl+Z)
- [x] 9.5 Sağ tık menüsü kapanırken çökme düzeltildi (menü tek sefer oluşturuluyor; açılır listede de aynı düzeltme)
- [x] 9.6 Uç noktalarda × pasif; grafik düz çizgi (hesapla birebir aynı)
- Canlı test: sürükleme, sağ tık → Sil, Geri al, menü/açılır liste dışarı tıklayarak kapatma — çökme yok

## Paket 10 — Ölçüm sağlamlığı — kod bitti, derlendi
- [x] 10.1 Kare medyanı + pozlama oturma beklemesi (sabit ışıkta 12/12 ölçüm 81–87, eskiden ~1/10 sapma)
- [x] 10.2 Parlak ışıkta kısa pozlama yalnız beyaza patlama (>%2 kırpılma) olunca
- [x] 10.3 Karanlıkta uzun pozlama şimdilik KAPALI (LowLightExtensionEnabled=false) — eski hali karanlığı aydınlık ölçebiliyordu
- [x] 10.4 Her log satırında pozlama/adım/kırpılma/yayılım
- [x] 10.5a Gündüz loş testi (docs/olcumler/1-gunduz-los.txt): -5 pozlamada loş = 0,1 (kör); -3'te 18. Beyaz ekran %100 → +%30 (yüz aydınlanıyor), siyah ekran etkisiz. Küçük lamba gündüz etkisiz. Tavan lambası -5'te 78, -3'te kırpılma → kısa pozlamaya geçti.
- [x] 10.5b p14 (7 Aralık) — kod bitti, incelendi, derlendi (0 hata), selftest OK:
  - Taban pozlama -3; karanlıkta (<10) bir kez -2, sonuç ≤10'a sınırlı (oran 2,4); -1 yasak
  - Lamba kameraya bakıyorsa (yüz <10, kırpılma %0,3–2) parlak hücreler+komşuları atılıp çevre medyanı; log'da isik-kaynagi=1
  - Yeni varsayılan eğri: 0→Min, 20→40, 70→70, 180→Max
  - Eski config ilk açılışta bir kez taşınır: yedek config.olcek1-yedek.json, eğri sıfırlanır, diğer ayarlar korunur
  - Canlı denenmedi (kamera ölçümü yok). Küçük eksik: Gelişmiş sayfasındaki pozlama kutusu hâlâ -1'e izin veriyor (kayıtta -2'ye kırpılıyor)
- [ ] Akşam: kalibrasyon (karanlık / ders masası / tavan lambası) — değerler kontrol yerine geçer
- [ ] 10.5 AKŞAM testi (docs/olcumler/2-aksam-los.txt, 3-karanlik.txt) — betik scratchpad\olc2.ps1 (-5 ve -3, 3'er ölçüm): tam karanlık / tek lamba / fener açılı / oda ışığı — taban ölçüm karanlıkları ayırt ediyor mu? Etmiyorsa uzun pozlama piksel bazında doğrusallaştırılarak geri gelir
- [x] 10.5 Akşam sonuçları (2-aksam-los.txt, 3-karanlik.txt):
  - Tam karanlık: -5 ve -3'te 0 (beyaz ekran %100 → 0,4)
  - Küçük lamba arkadan yüze: 0 | 45° açılı: -3'te 0,7 | 25° kameraya: -3'te ~30 (%1,5 kırpılma, parlama — yanıltıcı)
  - Tavan lambası: -5'te 12–20 (oynak), -3'te 69–75
  - Ders masası (lamba yalnız masada, gerçek kullanım; ekran %100): -5 → 0 | -3 → ~20 | -2 → ~48 | -1 → ~25 (-1, -2'den düşük: sürücü sınırı, kullanılmaz)
  - Sonuç: -5 karanlıkta kör; -3 karanlık / ders masası / tavan lambasını ayırıyor; -2 karanlıkta en hassas
- Betik: scratchpad\dongu.ps1 (3,5 dk dry-run döngüsü)

## Paket 11 — Görüşme koruması — BİTTİ, canlı doğrulandı
- [x] 11.1 Kayıt defteri bu Windows sürümünde kamera kullanımını yazmıyor → Windows sensör etkinlik izleyicisi (IMFSensorActivityMonitor)
- [x] 11.2 Kamera başka uygulamadayken periyodik, otomatik ve arayüz ölçümleri atlanıyor; "kamera meşgul" = [SKIP]
- [x] 11.3 Gizli test komutu: --camera-in-use
- Not: algılama ölçüme ~1,2 sn ekliyor (ileride ilk gerçek rapor gelince erken çıkılabilir)

## Gündüz testleri (6 Aralık) — docs/gunduz-testleri.txt
- Oda 53–58 | tavan lambası+perde 116–118 | +fener açılı 117 | +fener doğrudan 123 (%0,9 kırpılma) — hepsi tutarlı

## Arayüz testi (6 Aralık)
- [x] Parlaklık kapsülü sürükleme: ekran anında değişiyor (100→94→79→74→59→43)
- [x] Elle değişiklik → "Bunu hatırlayayım mı?" bildirimi çıkıyor
- [x] "Hatırla": eğriye nokta ekliyor, bildirim kapanıyor (küçülme kullanıcıdandı, uygulama hatası değil)
- [x] "Varsayılana dön": onay penceresi → Min %10, Max %100, Normal, 1200 ms, varsayılan eğri; tema korunuyor
- [ ] Karar: varsayılan "Karanlıkta" %10 mu %0 mı olsun (kullanıcı %0 istemişti)
- [x] p12: bildirim yalnız ≤15 dk'lık ölçümle; "Hatırla" eski ölçümde önce yeniden ölçer (canlı denenmedi, kod incelendi)
- [x] p12: kapsül pencereye sığıyor (normal + tam ekran ekran görüntüsüyle doğrulandı)
- [x] p12: öğrenilen noktayla çelişen eski noktalar siliniyor (selftest örneği geçiyor)

## Paket 13 — Kurulum dosyası — BİTTİ, canlı doğrulandı
- [x] Simge (assets\app.ico, tools\make-icon.ps1), sürüm 2.0.0
- [x] .NET gerektirmeyen tek dosya exe; Inno Setup ile dist-setup\AutoCamBrightness-Setup-2.0.0.exe (~45 MB)
- [x] Yönetici izni yok; Başlat menüsü kısayolları; açılış görevi kurulan exe'ye; kaldırınca ayarlar korunur
- [x] Açık uygulama kurulum/kaldırmada önce normal, gerekirse zorla kapatılıyor
- Yeniden üretmek için: build-setup.ps1

## Paket 8 — İPTAL (kullanıcı: saat profili ve ekstra karartma gerek yok)

## Yeniden kalibrasyon gereken değişiklikler (ışıkla birlikte yapılacak)
- 1.1 beyaz dengesi kilidi: renk dengesi değişince Y değerleri biraz kayabilir → eğriyi kontrol et.
- 4.1 uzun pozlama ve 4.2 kırpılmış ortalama: Sensör Y ölçeği değişir → **eğri baştan kalibre edilmeli**
  (karanlık / tek küçük lamba / loş oda / normal oda / aydınlık — 5 nokta).
- 4.3 satır sırası düzeltilirse çevre/merkez bölgesi değişir → yeniden kalibre.
- Lux tahmini (K, gamma) 4.x sonrası yeniden hesaplanmalı.
- [x] 7 Aralık lux kalibrasyonu (telefon lux ölçer, -3 ölçeği): 224 lux ↔ Y~310, 23 lux ↔ Y 58,5, 310 lux ↔ Y 464 (3 nokta, log-uyum) → K=5,136, gamma=0,7727 (hata ±%10) (kullanıcı config'ine yazıldı; kod varsayılanı hâlâ 15,427/0,2936)
- Not (6 Aralık deneme ölçümü): oda ışığında Y=107, tahmin ~742 Lux çıktı → Lux tahmini abartılı, K/gamma kalibrasyonu şart.

## 7 Aralık akşam — Claude doğrudan kodladı (Antigravity yok)
- [x] Saatin yanında simge: X ile kapatınca tepside kalır, sağ tık Çıkış ile tamamen kapanır; ikinci açılış mevcut pencereyi getirir
- [x] Kurulum/kaldırma çalışan uygulamayı GuiExit sinyaliyle kapatır (eski sürümlerde taskkill yedeği)
- [x] Lux varsayılanı K=5,136 gamma=0,7727 (ölçek sürümü 3; kalibre edilmemiş eski değerler bir kez güncellenir)
- [x] Kart satırlarında koyu çizgiler: kenar yumuşatma açıkken dolgu yarım piksel kalıyordu (RoundedCard.PaintChildInCard)
- [x] Grafik: çizgi ilk/son noktadan grafiğin kenarına kadar düz devam eder
