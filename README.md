# WorkFlow.Mvc

WorkFlow V2.2, kişisel ve ortak projeleri planlamak için geliştirilmiş bir ASP.NET Core MVC uygulamasıdır. Proje üyeleri görevleri ortak Liste, Kanban ve Takvim üzerinden yetkilerine göre yönetebilir.

## Mevcut özellikler

| Alan | Neler yapabilirsiniz? |
| --- | --- |
| Başlangıç | Herkese açık ana sayfadan özellikleri inceleyebilir, kayıt olabilir veya giriş yapabilirsiniz. |
| Projelerim | Renk paleti, özel renk, ikon seçimi ve canlı önizlemeyle proje oluşturabilir veya düzenleyebilirsiniz. Genel Bakış, Liste, Pano ve Takvim sekmeleri arasında geçiş yapabilir, aktif ve arşivlenmiş projeleri ayrı inceleyebilirsiniz. |
| Üyeler ve davetler | Yetkili kişiler, kayıtlı bir kullanıcıyı e-posta adresiyle davet edebilir ve proje rollerini yönetebilir. Alıcı daveti uygulamadaki Davetler ekranında kabul veya reddeder. |
| Görev Listesi | Sol menüden erişebildiğiniz etkin projelerin görevlerini veya tek projenin görevlerini açabilir, görev kodu, başlık veya açıklamayla arama yapabilir ve sorumlu, durum ya da önceliğe göre filtreleyebilirsiniz. |
| Görevlerim | Projeler arasında Bana Atananlar, Oluşturduklarım ve Tüm Görevler görünümlerini kullanabilirsiniz. |
| Kanban | **Yapılacak**, **Devam ediyor** ve **Tamamlandı** sütunlarından görev açabilir ve kart taşıyabilirsiniz. Sürükle-bırak ve durum seçicisi PostgreSQL'e kaydeder; başarısız istekte kart eski sütununa döner. |
| Takvim | Teslim tarihlerini pazartesi başlayan **Gün**, **Hafta** ve **Ay** görünümlerinde inceleyebilirsiniz. Yoğun günlerde ek görevler açılabilir. Tarihsiz görevler ayrı listelenir. |
| Profil ve ayarlar | Görünen ad ve Hakkımda alanını düzenleyebilir, profil fotoğrafı yükleyebilir, değiştirebilir veya kaldırabilirsiniz. Profilde kayıtlıysa üyelik tarihi görünür. Hesap Ayarları'nda parola ve tema değiştirilebilir. |

Arayüz Türkçedir, açık ve koyu temayı destekler ve mobil ekranlara uyarlanır. Takvim İstanbul yerel günlerini kullanır; teslim tarihleri PostgreSQL'de UTC olarak saklanır.

Her görev bir projeye bağlıdır. Yeni görevde bir proje seçebilir veya varsayılan projeyi kullanabilirsiniz. `WF` kodu her hesabın tek varsayılan projesine ayrılmıştır. Diğer proje kodları sistem genelinde benzersizdir. Proje oluşturulurken görev kodu öneki belirlenir. Örneğin `BP` projesi `BP-001` ile başlar. Sonradan proje kodunu düzenlediğinizde görev öneki ve mevcut görev kodları korunur. Arşivlenen projelerin görevlerini Projelerim ekranından okuyabilirsiniz. Görev eklemek, düzenlemek, silmek veya durum değiştirmek için projeyi yeniden etkinleştirin.

## Proje rolleri ve görev atama

Projeler özeldir. Proje sahibi ve daveti kabul eden üyeler erişebilir. Bekleyen davet proje erişimi vermez. Davetler gönderildikten sonra uygulama içinde görünür ve bekleyen, kabul edilen, reddedilen veya iptal edilen durumlarıyla kaydedilir. Bir kullanıcı için aynı projede tek bekleyen davet bulunabilir.

| Rol | İzinler |
| --- | --- |
| Owner | Proje ayarları, arşivleme ve geri açma, davetler, diğer üyelerin yönetimi ve görev işlemleri |
| Admin | Proje ayarları, Member ve Viewer rollerindeki üyelerin ve davetlerin yönetimi, görev işlemleri |
| Member | Ortak görünümler, görev oluşturma, düzenleme, durum değiştirme, silme ve atama |
| Viewer | Ortak görünümler ve görev ayrıntılarını okuma |

Owner rolü proje sahibine bağlıdır ve üye yönetimi üzerinden değiştirilemez. Arşivde görevler salt okunur. Görevlerde oluşturucu ayrı saklanır ve kabul edilmiş üyeler arasından bir sorumlu seçilebilir. Seçicide kullanıcı arama, kendine atama ve atamayı kaldırma bulunur. Bir üyelik kaldırıldığında ilgili projedeki atamalar temizlenir ve görev kayıtları korunur.

Görevlerim görünümleri ve tek sorumlu akışı için Linear, proje içi rol sınırları için Jira referans alındı. [Linear Görevlerim](https://linear.app/docs/my-issues) · [Linear görev atama](https://linear.app/docs/assigning-issues) · [Jira proje erişimi](https://support.atlassian.com/jira-software-cloud/docs/manage-how-people-access-your-team-managed-project/)

## Teknolojiler ve mimari

- **C# ve .NET 10** · ASP.NET Core MVC, Razor ve ASP.NET Core Identity
- **PostgreSQL 17** · Entity Framework Core ve Npgsql
- **Arayüz** · HTML, CSS, JavaScript ve WorkFlow'un Pen.dev kaynaklı bileşenleri
- **Profil fotoğrafı** · SkiaSharp ile görüntü doğrulama ve yeniden kodlama
- **Geliştirme** · JetBrains Rider, Docker, Git ve izole HTTPS/Chrome regresyonları

| Katman | Sorumluluk |
| --- | --- |
| Controllers | HTTP rotaları, yetki kontrolü ve ekran akışları |
| Views ve ViewModels | Razor arayüzü, form alanları, doğrulama ve kullanıcı geri bildirimi |
| Services | Proje erişimini, işlem bazlı rol yetkilerini, davet ve atama akışlarını, görev kodu üretimini ve profil fotoğrafı işlemeyi yönetir. |
| Models, Data ve Migrations | Identity kullanıcılarını, proje-görev ilişkilerini, üyelikleri, davetleri ve görev atamalarını PostgreSQL'e eşler. |

### Identity ve görev erişimi

ASP.NET Core Identity parolaları hash olarak saklar ve HTTPS üzerinden güvenli oturum çerezi kullanır. Girişte deneme sınırlaması uygulanır. Durum değiştirme, profil güncelleme, fotoğraf işlemleri ve çıkış gibi yazma istekleri CSRF korumalıdır.

Sunucu, proje ve görev erişimini oturum sahibi ile proje rolüne göre doğrular. Liste, Kanban, Takvim, sayaçlar ve doğrudan bağlantılar aynı erişim kapsamını kullanır. Görev kartlarındaki üye fotoğrafları proje erişimi doğrulandıktan sonra gösterilir. JPEG veya PNG yüklemeleri 2 MiB ve her boyutta 2048 piksel ile sınırlandırılır. Doğrulanan görüntü yeniden kodlanıp PostgreSQL'de saklanır.

## Yerel kurulum

1. Bu depoyu klonlayın. Rider'da depo içindeki **WorkFlow.Mvc.csproj** dosyasını açın ve .NET 10 SDK'yı seçin.
2. PostgreSQL 17'yi yerel olarak çalıştırın. Docker ile yeni kurulumda, Git dışındaki **.local-checkpoints/postgres.env** dosyasına **POSTGRES_DB**, **POSTGRES_USER** ve **POSTGRES_PASSWORD** değerlerini ekleyin. Geliştirme örneğinde veritabanı **workflow_db**, rol **workflow_user** ve yerel port **5433**. Yeni konteyneri bir kez oluşturun:

   ~~~powershell
   docker run -d --name workflow-postgres --env-file .local-checkpoints/postgres.env --publish 127.0.0.1:5433:5432 --mount source=workflow-pgdata,target=/var/lib/postgresql/data postgres:17
   ~~~

   Mevcut **workflow-postgres** konteyneriniz ve veritabanınız varsa bunları kullanın.
3. **ConnectionStrings:WorkFlowDb** değerini projenin **User Secrets** yapılandırmasına ekleyin. PostgreSQL host, port, veritabanı, rol ve kendi parolanızı kullanın. Diğer çalışma ortamlarında bağlantıyı **ConnectionStrings__WorkFlowDb** üzerinden güvenli biçimde sağlayın.
4. Geliştirme sertifikasını hazırlayın:

   ~~~powershell
   dotnet dev-certs https --trust
   ~~~

5. Şema için aşağıdaki migration bölümünü uygulayın. Rider'da **WorkFlow.Mvc** için **.NET Project** Run Configuration seçin ve **ASPNETCORE_ENVIRONMENT=Development** ayarını kullanın. **Run** sonrasında terminalde bildirilen adresi açın. Varsayılan adres **https://localhost:5003**.

### EF Core migration kullanımı

Uygulama açılışta şema değişikliği yapmaz. Proje ile uyumlu **dotnet-ef 10.0.14** aracını kullanın. Hedef veritabanını doğrulayın ve SQL'i önce gözden geçirin:

~~~powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef migrations list --project WorkFlow.Mvc.csproj
dotnet ef migrations script --idempotent --project WorkFlow.Mvc.csproj
~~~

Yeni ve boş bir yerel veritabanını hazırlamak için **dotnet ef database update --project WorkFlow.Mvc.csproj** komutunu kullanabilirsiniz. Mevcut veri içeren bir veritabanında önce tam yedek alın, geri yüklemeyi ayrı bir kopyada doğrulayın ve migration'ı o kopyada deneyin.

Çoklu proje migration'ı mevcut görevleri sahiplerinin varsayılan projesine bağlar. İş birliği migration'ı davet tablosunu ekler ve mevcut proje sahiplerinin Owner üyeliğini güvenceye alır. Görev kimlikleri, `WF` kodları, oluşturucular, tarihler ve içerik korunur. Sahibi bulunmayan eski kayıtlar, kullanıcılara kapalı arşiv projesinde saklanır. Migration uygulandıktan sonra Rider Run, mevcut **ConnectionStrings:WorkFlowDb** ayarıyla **workflow_db** üzerinde çalışır. İzole test bağlantısı ayrıca yapılandırılır.

## Test ve sunum

~~~powershell
dotnet build -c Release
dotnet build Tests/WorkFlow.Stage1Checks/WorkFlow.Stage1Checks.csproj -c Release
dotnet Tests/WorkFlow.Stage1Checks/bin/Release/net10.0/WorkFlow.Stage1Checks.dll
~~~

Son komut veritabanı gerektirmeyen kontrolleri çalıştırır. PostgreSQL, HTTPS ve Chrome regresyonları için [izole test yönergelerini](Tests/README.md) kullanın. Yazma testleri ayrı bir test veritabanı ve kısıtlı rol gerektirir. Canlı veya normal geliştirme veritabanı yazma testi hedefi olarak kullanılmaz.

Geliştirme verilerinden ayrı bir sunum hazırlamak için [izole HTTPS demo rehberine](Docs/PresentationDemo.md) bakın. Demo veritabanının şeması çalıştırılan sürümle eşleşmelidir. Parolaları, bağlantı dizelerini, sertifikaları, yedekleri ve yerel kontrol dosyalarını Git dışında tutun.

## Sonraki geliştirme başlıkları

- Görev takipçileri, yorumlar ve değişiklik geçmişi
- E-posta doğrulama, parola sıfırlama ve çok faktörlü kimlik doğrulama
