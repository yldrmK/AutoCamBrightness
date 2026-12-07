**Başlık:** Ölçüm doğruluğu, yeni arayüz, kurulum dosyası ve karanlık oda düzeltmesi

Selam! Uygulamayı ASUS ROG Strix G16'mda bir süre kullandım ve geliştirdim. Hepsini birden gönderiyorum; istediğini al, istemediğini söyle.

### Ölçüm
- Aynı ışıkta ölçüm bazen çok farklı çıkıyordu (ör. 180 → 2130 lux). Artık birkaç kare alınıp ortanca değer kullanılıyor ve pozlamanın oturması bekleniyor. Sabit ışıkta 12 ölçümün 12'si tutarlı.
- Bu kamerada -5 pozlama loş ve karanlık ortamda hep 0 okuyordu. Taban pozlama -3 yapıldı, çok karanlıkta bir kez -2 ile ölçülüyor (-1 bu sürücüde -2'den daha koyu çıkıyor, kullanılmıyor). Görüntü beyaza patlarsa otomatik olarak kısa pozlamaya geçiyor.
- Lamba doğrudan kameraya bakınca odanın aydınlık sanılması engellendi.
- Lux tahmini telefondaki lux ölçerle kalibre edildi (23 / 224 / 310 lux, yaklaşık ±%10).
- Ölçümlerin hepsi `docs/olcumler/` içinde.

### Sağlamlık
- Görüntülü görüşmede kamera başka uygulamadayken ölçüm atlanıyor (Windows sensör etkinlik izleyicisi).
- Ayarlar ve kayıtlar `%LOCALAPPDATA%\AutoCamBrightness` içinde. Eski konumdaki ayarlar bir kez taşınıyor, bozuk ayar dosyası yedeklenip yeniden oluşturuluyor.
- Parlaklık geçişleri telefondaki gibi yumuşak. Küçük ışık değişimlerinde parlaklık oynamıyor.

### Arayüz
- Sade ana ekran: Şimdi Ayarla, "Bu parlaklığı beğendim", Karanlıkta / Aydınlıkta / Duyarlılık sürgüleri (canlı önizlemeli).
- Elle parlaklık değiştirince "Bunu hatırlayayım mı?" bildirimi çıkıyor ve eğri öğreniliyor.
- Kalibrasyon grafiğindeki noktalar sürüklenebiliyor; çift tıkla ekleme, sağ tıkla silme, Ctrl+Z ile geri alma var.
- Pencereyi X ile kapatınca uygulama saatin yanında kalıyor (tıkla: pencereyi aç; sağ tık: Şimdi Ayarla / Aç / Çıkış). Çıkış deyince tamamen kapanıyor. İkinci açılış yeni pencere açmıyor, mevcut pencereyi getiriyor. Ölçümü yine zamanlanmış görevler yapıyor.
- Windows açılışında pencere açmadan saatin yanında başlıyor (`--tray`). Kurulumda seçenek olarak geliyor, Ayarlar → Başlangıç'tan kapatılabiliyor.

### Kurulum
- Inno Setup ile tek dosyalık kurulum (`build-setup.ps1`). .NET ve yönetici izni gerektirmiyor.
- Senin MSIX paketleme değişikliğini de birleştirdim. Tek çakışma `.csproj` içindeki simge satırıydı.

Not: Ölçek değiştiği için eski kalibrasyon eğrileri ilk açılışta bir kez sıfırlanıyor (önce yedek alınıyor).
