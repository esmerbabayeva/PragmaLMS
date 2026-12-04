# 🎓 Pragma LMS — Müasir Tədris İdarəetmə Sistemi
**Final Layihə #20 · Code Academy · .NET 10 & ASP.NET Core**

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![EF Core 10](https://img.shields.io/badge/EF%20Core-10.0-512BD4?logo=dotnet&logoColor=white)](https://learn.microsoft.com/ef/core/)
[![Tailwind CSS](https://img.shields.io/badge/Tailwind-3.4-38B2AC?logo=tailwindcss&logoColor=white)](https://tailwindcss.com/)
[![Alpine.js](https://img.shields.io/badge/Alpine.js-3.x-8BC0D0?logo=alpinedotjs&logoColor=white)](https://alpinejs.dev/)
[![Tests](https://img.shields.io/badge/Tests-dotnet%20test-success)](https://xunit.net/)

**Pragma LMS** — .NET 10 platformasında **Onion Architecture** prinsipləri əsasında layihələndirilmiş, yüksək təhlükəsizlikli və akademik biznes qaydalarına cavab verən onlayn tədris platformasıdır. Sistem tələbə və müəllimlər üçün interaktiv tədris pleyeri, kohort əsaslı akademik qiymətləndirmə (30/30/40), 7 günlük server-tərəfli davamiyyət qaydası, ClosedXML ilə 3 vərəqli Excel dərəcə jurnalı, QuestPDF ilə 2 növ vektorlu sertifikat generatoru (Diplom və İştirak), Duolingo üslubunda Gamifikasiya (Streak, XP, Badges) və Google Gemini süni intellekt mentoru təklif edir.

---

## 🏛️ Arxitektura (Onion Architecture & Port Bölgüsü)

Layihə strict Onion Architecture qaydalarına riayət edir. İnzibatçı MVC Paneli verilənlər bazasına birbaşa çıxış əldə etmir, yalnız `IPragmaApiClient` (typed HttpClient) vasitəsilə REST API ilə əlaqə saxlayır.

```mermaid
flowchart TD
    subgraph Presentation ["Presentation Layer"]
        PORTAL["Tələbə & Müəllim Portalı\n(Alpine.js 3 + Tailwind CSS)\nHTTPS: 7143 / HTTP: 5298"]
        ADMIN["Müstəqil MVC Admin Panel\n(ASP.NET Core 10 MVC)\nHTTP: 5089 / HTTPS: 7241"]
        API["Pragma.API\n(RESTful API + Scalar OpenAPI + JWT Bearer)\nHTTPS: 7143 / HTTP: 5298"]
    end

    subgraph Infrastructure ["Infrastructure Layer"]
        INFRA["Pragma.Infrastructure\n(EF Core 10, SQL Server LocalDB, Identity,\nQuestPDF Generator, ClosedXML Exporter)"]
    end

    subgraph Application ["Application Layer"]
        APP["Pragma.Application\n(CQRS / Services, FluentValidation,\nICertificateEligibilityPolicy, DTOs, Result Pattern)"]
    end

    subgraph Domain ["Domain Layer (Core)"]
        DOM["Pragma.Domain\n(Entities, Enums, Value Objects, Domain Exceptions)"]
    end

    PORTAL -->|"Fetch API + Bearer JWT"| API
    ADMIN -->|"Typed IPragmaApiClient"| API
    API --> APP
    INFRA --> APP
    APP --> DOM
    INFRA -.-> DOM
```

### Şəbəkə Portları və Ünvanlar (launchSettings.json):
| Tətbiq | Port | Ünvan | Qeyd |
| :--- | :--- | :--- | :--- |
| **Pragma Web API** | `5298` (HTTPS: `7143`) | `http://localhost:5298` / `https://localhost:7143` | REST API və statik fayllar |
| **Scalar API Sənədləri** | `5298` (HTTPS: `7143`) | `http://localhost:5298/scalar/v1` | OpenAPI interaktiv sənədləşmə |
| **Tələbə & Müəllim Portalı** | `5298` (HTTPS: `7143`) | `http://localhost:5298/portal/index.html` | SPA interfeysi (Alpine.js) |
| **Müstəqil Admin Panel** | `5089` (HTTPS: `7241`) | `http://localhost:5089` / `https://localhost:7241` | ASP.NET Core MVC (DB-siz) |

---

## 🔑 Test Hesabları və İlkin Məlumatlar (**Yalnız Development / Demo**)

> [!CAUTION]
> Bu bölmədəki 8 demo hesab **YALNIZ `Development` və `Testing` mühitləri** üçündür (`Seed:DemoData` + `setup-dev.ps1`). **`Production` mühitində demo hesablar və nümunə məlumatlar avtomatik olaraq deaktiv edilir.** Production-da boş bazaya ilk giriş üçün aşağıdakı *Production Quraşdırma və İlk Admin Bootstrap* bölməsinə baxın.

Sistem `Development` mühitində işə düşdükdə zəngin və real ssenarilərə uyğun seed məlumatları ilə avtomatik təmin olunur:

| Rol | Ad Soyad | Email | Şifrə Tənzimlənməsi | Təyinat & Xüsusiyyət |
| :--- | :--- | :--- | :--- | :--- |
| **Admin** | Pragma SuperAdmin | `admin@pragma.edu.az` | `Seed:AdminPassword` ilə təyin olunur | MVC Admin Panel (Port 5089) tam idarəetmə |
| **Müəllim** | Rəşad Əliyev | `teacher@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Kohort jurnalı, davamiyyət və qiymətləndirmə |
| **Instructor** | Kənan Məmmədov | `instructor@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Kurs, modul və dərs kurrikulum idarəsi |
| **Tələbə 1** | Aytac Fətəliyeva | `aytac@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | 100% bitirilmiş kurs, Fəxri Diplom sahibi |
| **Tələbə 2** | Leyla Qasımova | `leyla@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | 7 günlük Streak, 210 XP, Liderlər Cədvəli #1 |
| **Tələbə 3** | Əli Məmmədov | `ali@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | 3 günlük Streak, 75 XP, Aktiv tələbə |
| **Tələbə 4** | Rüstəm Babayev | `rustem@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Backend kursu 60%, AI kursu 30% |
| **Tələbə 5** | Sabina Salmanova | `sabina@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Frontend kursu bitirilib, 9 günlük streak, 260 XP |
| **Tələbə 6** | Xumar Osmanova | `xumar@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Frontend kursu 70%, Backend kursu 20% |
| **Tələbə 7** | Fuad Ələkbərli | `fuad@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | AI kursu bitirilib, Backend kursu 40% |
| **Canlı dərs müəllimi** | Müəllim | `live.teacher@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | «LIVE-DEMO: Canlı dərs yoxlaması» qrupunun müəllimi. Hər tətbiq başlanğıcında qrupa *indi + 10 dəqiqə* vaxtına planlanmış Jitsi canlı dərsi yenidən qurulur |
| **Canlı dərs tələbəsi** | Xanımana Babayeva | `xanimana@pragma.edu.az` | `Seed:DefaultPassword` ilə təyin olunur | Eyni qrupun tələbəsi: qrup səhifəsindən canlı dərsə qoşulur |

> [!NOTE]
> Təhlükəsizlik qaydalarına əsasən layihə mənbə kodunda heç bir sabit şifrə saxlanılmır. Demo istifadəçi şifrələri `dotnet user-secrets` və ya mühit dəyişənləri (`SEED_ADMIN_PASSWORD`, `SEED_DEFAULT_PASSWORD`) vasitəsilə təyin edilir.

---

## ⚙️ Konfiqurasiya və Mühit Dəyişənləri

Təhlükəsizlik baxımından sirlər koda yazılmır, `dotnet user-secrets` və ya mühit dəyişənləri ilə idarə olunur:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=PragmaLMS_Db;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"
  },
  "Jwt": {
    "SecretKey": "",
    "Issuer": "PragmaAPI",
    "Audience": "PragmaClient",
    "ExpiryMinutes": 120
  },
  "AdminPanel": {
    "Url": "http://localhost:5089"
  },
  "Certificate": {
    "PublicBaseUrl": "http://localhost:5298"
  },
  "Cors": {
    "AllowedOrigins": [
      "http://localhost:5089",
      "http://localhost:5298",
      "https://localhost:7143",
      "http://localhost:8081",
      "http://localhost:8082"
    ]
  },
  "Seed": {
    "DemoData": true,
    "AdminEmail": "admin@pragma.edu.az",
    "AdminPassword": "<user-secrets və ya mühit dəyişəni ilə təyin edin>",
    "DefaultPassword": "<user-secrets və ya mühit dəyişəni ilə təyin edin>"
  }
}
```

---

## ⚡ Sürətli Başlanğıc

- **SDK və Baza:** `.NET 10 SDK` (`net10.0`), SQL Server LocalDB (`(localdb)\mssqllocaldb`).
- **`dotnet user-secrets` açarları (`src/Pragma.API`):**

| Açar | Məqsəd |
| :--- | :--- |
| `Jwt:SecretKey` | JWT imzalama açarı (min 32 simvol) |
| `Seed:AdminPassword` | Demo Admin (`admin@pragma.edu.az`) şifrəsi |
| `Seed:DefaultPassword` | Demo Müəllim/Instructor/Tələbə (`teacher@`, `instructor@`, `student@`, `leyla@`, `ali@pragma.edu.az`) şifrəsi |
| `JaaS:AppId` | Jitsi as a Service (8x8.vc) App ID |
| `JaaS:KeyId` | JaaS API Key ID |
| `JaaS:PrivateKey` | JaaS RSA Private Key (PEM) |

- **İşə salma:** API + Portal (`http://localhost:5298`) → `dotnet run --project src/Pragma.API`; MVC Admin (`http://localhost:5089`) → `dotnet run --project src/Pragma.Admin`.

### Qruplarım (Canlı Dərs Otağı)
Portalın `#groups` və `#groups/<id>` bölməsi Google Classroom üslubunda qrup mərkəzi təqdim edir (Lent/elanlar, gələcək və keçmiş dərslər, iştirakçılar və daxili JaaS video otağı). Tələbələr yalnız aktiv üzv olduqları qrupları, Müəllim/Instructor öz tədris etdiyi qrupları, Admin isə bütün qrupları görür. Müəllim istənilən vaxt «Dərsi indi başlat» və ya planlı dərs üzərindən canlı dərsi başlada bilər (`start-now` idempotentdir); tələbə üçün qoşulma düyməsi yalnız müəllim otağa girdikdən sonra polling ilə aktivləşir. Müəllim zəngdə olduqda sistem hər 40 saniyədən bir heartbeat göndərir; müəllim otaqdan ayrılıb 120 saniyə ərzində qayıtmazsa dərs avtomatik `Ended` statusuna keçir.

**Qrup hüquqları (server tərəfində `CohortHostAccess`):**

| Rol | Qrupları görür | Dərsi başladır / cədvəl yaradır, dəyişir, ləğv edir, silir |
| :--- | :--- | :--- |
| Teacher | Müəllimi olduğu qruplar | Bəli, yalnız öz qrupunda |
| Instructor (təsdiqlənmiş) | Kursunun müəllimi olduğu qruplar | Bəli, yalnız öz kursunun qruplarında |
| Instructor (təsdiq gözləyir) | Heç biri | Xeyr, `403 InstructorPendingApproval` |
| Admin | Bütün qruplar (yalnız baxış) | Xeyr, `403 LiveSession.AdminCannotManage` |
| Moderator | Müəllimi olmadığı üçün heç biri | Xeyr, `403 LiveSession.NotCohortHost` |
| Student | Aktiv üzv olduğu qruplar | Xeyr, yalnız müəllim otaqdadırsa qoşulur |

Başqa kursun Instructor-u həmin qrupa daxil olduqda `403 Group.AccessDenied` alır, portal bunu «Bu qrupa giriş icazəniz yoxdur» mesajı ilə göstərir. Heartbeat göndərməyən (məs. brauzer bağlanıb) `Live` sessiya planlı başlanğıc + müddət + 30 dəqiqə keçdikdən sonra avtomatik `Ended` olur. Seed heç vaxt `Live` statuslu sessiya yaratmır.

### Vaxt qaydası (UTC / Asia/Baku)
* Bazada bütün vaxtlar UTC saxlanılır (`*Utc` sahələri), UI-da `Asia/Baku` vaxtı ilə göstərilir.
* «Gün» anlayışı olan hər qayda Bakı gününə görə hesablanır: streak günləri, «bu gün» öyrənmə dəqiqələri, final layihə son tarixi. Məsələn, Bakı vaxtı 03:59 və 04:01 eyni gündür (UTC-də isə fərqli günlərdir).
* Server kodu `TimeProvider` (`GetBakuNow()` / `GetBakuToday()`) istifadə edir. Testlər sabit saatla gün sərhədlərini yoxlayır.

### Rate limit qaydaları
Limit aşıldıqda `429` + `ProblemDetails` (`code: RateLimit.TooManyRequests`, `retryAfterSeconds`, `Retry-After` başlığı) qayıdır. Pəncərə 1 dəqiqəlik fixed window-dur.

| Siyasət | Limit / dəq | Açar | Endpoint-lər |
| :--- | :---: | :--- | :--- |
| `auth` | 10 | Müştəri IP | `auth/register`, `auth/login`, `auth/google`, `auth/passwordless/request`, `auth/passwordless/verify`, `account/email`, `account/email/resend`, `account/password`, `account/set-password` |
| `session` | 60 | İstifadəçi, yoxdursa IP | `auth/refresh`, `account/avatar` (POST/DELETE), `/hubs/notifications` |
| `verify` | 20 | Müştəri IP | `certificates/verify/{code}` |
| `payments` | 20 | İstifadəçi, yoxdursa IP | `subscription/checkout*` |
| AI Mentor | 15 | İstifadəçi | `ai/ask`, `lessons/{id}/ai-ask` (controller daxilində `IMemoryCache`, `title: RateLimit.Exceeded`) |
| `ai` | 30 | İstifadəçi, yoxdursa IP | Program.cs-də təyin olunub, lakin heç bir endpoint-ə bağlanmayıb. Faktiki AI limiti yuxarıdakı 15/dəq-dir |

`Testing` mühitində limitlər 10 000-dir. Reverse proxy (nginx/Caddy) arxasında müştəri IP-sini düzgün görmək üçün `ForwardedHeaders:Enabled=true` və proxy ünvanı `ForwardedHeaders:KnownProxies` / `KnownNetworks` (Docker: `FORWARDED_HEADERS_ENABLED=true`, `FORWARDED_KNOWN_NETWORK=172.18.0.0/16`) yazılmalıdır. Əks halda yalnız loopback proxy-yə etibar edilir, bütün istifadəçilər proxy-nin IP-si ilə bir limit səbətinə düşür, startup-da xəbərdarlıq loqlanır. `ForwardLimit=1` saxta `X-Forwarded-For` zəncirinin yalnız etibarlı proxy-nin əlavə etdiyi son ünvanını qəbul edir.

### JaaS (8x8) konfiqurasiyası
| user-secrets açarı | Mühit dəyişəni (Docker) | Təsvir |
| :--- | :--- | :--- |
| `JaaS:AppId` | `JAAS_APP_ID` | JaaS App ID (`vpaas-magic-cookie-...`) |
| `JaaS:KeyId` | `JAAS_KEY_ID` | API Key ID (`<AppId>/<kid>`) |
| `JaaS:PrivateKey` | `JAAS_PRIVATE_KEY` | RSA private key (PEM; env-də sətir sonları `
` ilə) |
| `JaaS:Domain` | – | İxtiyari, default `8x8.vc` |

Konfiqurasiya dəyəri mühit dəyişənindən üstündür. Açarlar heç vaxt koda və ya `appsettings.json`-a yazılmır.

**JaaS açarı olmadıqda (fallback):**
* `JaaS:AppId` və ya `JaaS:PrivateKey` boşdursa (və `Daily:ApiKey` yoxdursa), API startup-da xəbərdarlıq loqlayır və açıq `https://meet.jit.si/<otaq>` linkini tokensiz qaytarır.
* Portal otağı səhifəyə daxil etmir: «Canlı dərs bu səhifəyə daxil edilə bilmədi (JaaS konfiqurasiya olunmayıb). Otağı yeni tabda açın.» mesajı və «Yeni tabda aç» düyməsi göstərilir.
* Müəllim səhifədə «otaqdadır» vəziyyətində qalır və heartbeat göndərməyə davam edir, ona görə tələbənin «Qoşul» düyməsi aktiv olur və dərs davamiyyəti işləyir.
* Məhdudiyyətlər: meet.jit.si-də moderator rolu JWT ilə verilmir (otağı ilk açan, adətən meet.jit.si hesabı ilə daxil olan şəxs moderator olur). Bulud qeydi yoxdur, qeyd linki müəllim tərəfindən `RecordingUrl` kimi əl ilə əlavə olunur.
* «Qeydi İzlə» pəncərəsi YouTube linklərini daxili pleyerdə, birbaşa video fayllarını (`.mp4`, `.webm`) `<video>` ilə oynadır. Digər platformalar üçün «Yeni tabda aç» düyməsi göstərilir.

### Real vaxt bildirişləri (SignalR)
Bildirişlər verilənlər bazasına (`Notifications`) mövcud `INotificationService` vasitəsilə yazıldıqdan dərhal sonra `INotificationPublisher` (`SignalRNotificationPublisher`) ilə yalnız hədəf istifadəçiyə (`Clients.User(userId)`) push olunur:

* **Hub ünvanı və hadisə:** `/hubs/notifications` (`NotificationHub`, `[Authorize]`). Serverdən müştəriyə `notificationReceived` hadisəsi göndərilir (`id`, `type`, `title`, `message`, `createdAtUtc`, `link`). Hub yalnız read-only bildiriş kanalıdır; müştəridən serverə çağırılan metod yoxdur və ilk qoşulmada köhnə bildirişlər göndərilmir (portal mövcud `/api/v1/notifications` endpoint-indən çəkir).
* **Auth (JWT, CORS, CSP, Rate Limit):** Brauzer WebSocket bağlantısında `Authorization` başlığı göndərə bilmədiyi üçün `JwtBearerEvents.OnMessageReceived` yalnız `/hubs` yolu üçün `access_token` query parametrini oxuyur (digər API yollarına tətbiq olunmur) və `NameIdentifierUserIdProvider` istifadəçi ID-sini normallaşdırır. CORS `"AllowAll"` policy-si `AllowedOrigins` / `Cors:AllowedOrigins` siyahısı ilə `AllowCredentials()` istifadə edir (`AllowAnyOrigin` yoxdur). `SecurityHeadersMiddleware` `connect-src`-ə yalnız cari `Host` üçün eyni origin `ws:` / `wss:` icazəsini əlavə edir (`*` yoxdur). Hub endpoint-i `session` rate limit siyasəti altındadır.
* **Reverse proxy tələbi (Nginx WebSocket / Upgrade):** Docker və ya istehsal mühitində API reverse proxy arxasında işlədikdə proxy WebSocket `Upgrade` və `Connection` başlıqlarını ötürməlidir (`docker-compose.yml`-də hazırda ayrı nginx konteyneri yoxdur; xarici nginx üçün nümunə):
  ```nginx
  location /hubs/ {
      proxy_pass http://pragma-api:8080;
      proxy_http_version 1.1;
      proxy_set_header Upgrade $http_upgrade;
      proxy_set_header Connection "Upgrade";
      proxy_set_header Host $host;
      proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
      proxy_set_header X-Forwarded-Proto $scheme;
      proxy_read_timeout 3600s;
  }
  ```
* **Fallback davranışı:**
  * **Server tərəfi:** Hub göndərişi xəta versə belə (`try/catch` + warning loq), bildirişin DB-yə yazılması və əsas biznes əməliyyatı (qiymət yazmaq, elan paylaşmaq və s.) uğurla tamamlanır.
  * **Portal tərəfi (`wwwroot/portal`):** Login olduqda `@microsoft/signalr` (`8.0.7`) `withAutomaticReconnect()` ilə qoşulur, token yenilənəndə yenidən qoşulur, logout-da dayanır. WebSocket bloklandıqda və ya hub `401`/`404` qaytardıqda konsola yalnız qısa xəbərdarlıq yazılır, sessiya qırılmır və mövcud 60 saniyəlik `/api/v1/notifications/unread-count` HTTP polling-i işləməyə davam edir.

#### Məlum məhdudiyyətlər
* **JWT yoxlaması yalnız qoşulma zamanı aparılır:** `JwtBearerEvents` (`OnMessageReceived` / `OnTokenValidated`) hub əl sıxması / bağlantısı qurularkən yoxlanır. Açıq qalan WebSocket bağlantısı tokenin vaxtı bitdikdən və ya istifadəçi hesabı deaktiv edildikdən sonra da dərhal kəsilməyə bilər (növbəti yenidən qoşulmada rədd olunur); brauzerdə logout zamanı client tərəfi hub bağlantısını dərhal dayandırır.
* **Backplane yoxdur (tək nüsxə):** SignalR yalnız prosesdaxili (in-memory) hub konteksti ilə işləyir (Redis və ya SQL/Azure SignalR backplane qoşulmayıb). API bir neçə paralel nüsxə (instance) ilə işlədilərsə, bir nüsxədə yaranan bildiriş başqa nüsxəyə qoşulmuş istifadəçiyə real vaxtda çatmaya bilər.
* **CDN asılılığı və SRI olmaması:** Portal `@microsoft/signalr@8.0.7` UMD faylını `cdn.jsdelivr.net`-dən SRI (`integrity` atributu) olmadan yükləyir. CDN əlçatmaz olduqda və ya bloklandıqda portal qırılmır və mövcud 60 saniyəlik HTTP polling fallback-i ilə işləməyə davam edir.

---

## 🚀 Quraşdırma və İşə Salma

### Tələblər:
* [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* Microsoft SQL Server LocalDB və ya SQL Server 2022+

### 1. Repozitoriyanı klonlayın və yığın
```powershell
git clone https://github.com/your-username/PragmaLMS.git
cd PragmaLMS
dotnet build
```

### 2. İlk işə salma və Təhlükəsiz Konfiqurasiya Quraşdırması
Lokal mühitdə API-nin təhlükəsiz işləməsi üçün `Jwt:SecretKey` və demo istifadəçilərin (SuperAdmin, müəllim və tələbələr) şifrələrini `dotnet user-secrets` anbarına yazmaq üçün quraşdırma skriptini icra edin:

```powershell
./scripts/setup-dev.ps1
```

> **Qeyd (UserSecretsId):** Bu əməliyyat üçün `src/Pragma.API/Pragma.API.csproj` layihə faylında `<UserSecretsId>` parametri tələb olunur (əgər yoxdursa, skript avtomatik `dotnet user-secrets init --project src/Pragma.API` çağırır).
> 
> Skript aşağıdakıları təhlükəsiz təmin edir:
> - Əgər `Jwt:SecretKey` yoxdursa, `System.Security.Cryptography.RandomNumberGenerator` ilə 48 simvolluq kriptoqrafik təsadüfi açar generasiya edir və anbara qeyd edir (açar ekrana çap edilmir).
> - Admin və standart demo istifadəçi şifrələrini gizli (`Read-Host -AsSecureString`) soruşur, Identity mürəkkəblik tələblərini yoxlayır və anbara yazır.
> - Mənbə kodunda, appsettings fayllarında və ya repozitoriyada heç bir şifrə və ya açar saxlanılmır.

### 3. Verilənlər Bazasını Hazırlayın (Miqrasiyalar)
PowerShell 5.1-də hər bir əmri ayrı sətirdə icra edin:

```powershell
dotnet ef database update --project src/Pragma.Infrastructure --startup-project src/Pragma.API
```

*(Qeyd: Əgər mövcud lokal bazanı sıfırdan yeniləmək istəyirsinizsə, əvvəlcə `dotnet ef database drop --project src/Pragma.Infrastructure --startup-project src/Pragma.API -f`, sonra isə yuxarıdakı update əmrini icra edin).*

- `dotnet ef` aləti yoxdursa: `dotnet tool install --global dotnet-ef`.
- Bu addım ixtiyaridir: API Development rejimində işə düşəndə miqrasiyaları avtomatik tətbiq edir və demo seed-i yazır.
- Miqrasiya və API defolt olaraq `PragmaLMS_Db` (LocalDB) bazasını istifadə edir. Başqa baza üçün `ConnectionStrings__DefaultConnection` mühit dəyişənini təyin edin (həm `dotnet ef`, həm də `dotnet run` bunu nəzərə alır).
- Admin MVC API ünvanını `ApiSettings:BaseUrl` açarından oxuyur (defolt `http://localhost:5298/api/`).

### 4. Testləri İcra Edin
Bütün vahid və inteqrasiya testlərini yoxlayın:

```powershell
dotnet test
```

### 5. API və Tələbə Portalını İşə Salın
```powershell
dotnet run --project src/Pragma.API
```
* **Tələbə & Müəllim Portalı:** [http://localhost:5298/portal/index.html](http://localhost:5298/portal/index.html)
* **Scalar API Sənədləri:** [http://localhost:5298/scalar/v1](http://localhost:5298/scalar/v1)

### 6. Müstəqil MVC Admin Panelini İşə Salın (Ayrı Terminalda)
```powershell
dotnet run --project src/Pragma.Admin
```
* **Admin Paneli:** [http://localhost:5089](http://localhost:5089)

---

## 🐳 Docker ilə İşə Salma (İxtiyari)

> [!WARNING]
> **Dürüstlük Qeydi:** Bu Docker konfiqurasiyası Docker olmayan mühitdə statik olaraq hazırlanıb və sintaktik yoxlanılıb, host maşında Docker Desktop/Daemon işləmədiyi üçün **real konteynerdə sınaqdan keçməyib**.

> [!IMPORTANT]
> **Qeyd:** Pragma LMS üçün **əsas və tövsiyə olunan** işə salma üsulu yuxarıda göstərilən **yerli .NET 10 CLI** mühitidir. Docker mühiti tam izolyasiya və konteynerizasiya sınaqları üçün ixtiyari alternativdir.

> [!CAUTION]
> **CHANGE_ME Qorunması və Başlama Davranışı:** Əgər `.env.example` faylı birbaşa `.env` kimi kopyalanıb dəyərlər dəyişdirilmədən `docker compose up` edilərsə, `JwtKeyValidator` API konteynerinin startında `CHANGE_ME` açarını dərhal aşkar edir və prosesi xəta ilə dayandırır (Fatal Crash on Startup). `.env` daxilindəki bütün `CHANGE_ME_*` sahələri mütləq real güclü açar və şifrələrlə əvəzlənməlidir!

### `ASPNETCORE_ENVIRONMENT` Tənzimləməsi və Təsirləri:
`docker-compose.yml` daxilində API və Admin konteynerləri üçün `ASPNETCORE_ENVIRONMENT=Development` təyin edilmişdir:
* **AllowDemoUpgrade:** Development mühitində `Subscription:AllowDemoUpgrade` default olaraq `true` qəbul olunur və tələbələr üçün demo Pro keçidi açıq olur (Production-da isə default false-dur).
* **JWT Validasiyası:** Development mühitində də `CHANGE_ME` yer tutucusu və 32 simvoldan qısa açarlar qadağandır və serverin qalxmasının qarşısını alır.
* **Scalar / OpenAPI:** Development mühiti olduğu üçün `/scalar/v1` API sənədləşməsi aktiv qalır və brauzerdə əlçatandır.

### Port Təcridi Qaydası:
Yerli inkişaf və işləyən proseslərlə (`7143`, `5298`, `5089`) port toqquşmasının qarşısını almaq üçün Docker host portları `.env` faylından oxunur:
* **API Host Portu:** `8081` (Konteyner daxili: `8080`)
* **Admin Host Portu:** `8082` (Konteyner daxili: `8080`)
* **SQL Server:** `1433` (Konteyner daxili: `1433`, `mssql_data` qalıcı volume ilə)
* **Avatar Saxlama Qovluğu:** `pragma_avatars` qalıcı Docker volume-u `/app/avatars` (`Storage__AvatarsPath`) ünvanına bağlanır ki, konteyner yenidən qurulanda profil şəkilləri itməsin.

### Addım-addım Təlimat:

1. **Mühit Konfiqurasiyasını Yaradın:**
   ```powershell
   Copy-Item .env.example .env
   ```
2. **Məcburi Mühit Dəyişənlərini `.env` Daxilində Təyin Edin (Heç vaxt git-ə commit etməyin!):**
   * `MSSQL_SA_PASSWORD` — SQL Server SA üçün güclü şifrə
   * `JWT_SECRET_KEY` — Minimum 32 simvolluq təhlükəsiz JWT gizli açarı
   * `SEED_ADMIN_PASSWORD` — İlkin sistem inzibatçısının şifrəsi
   * `SEED_DEFAULT_PASSWORD` — Demo müəllim və tələbələr üçün şifrə
   * `API_PORT` (default `8081`) və `ADMIN_PORT` (default `8082`)

3. **Konteyner Konfiqurasiyasını Yoxlayın:**
   ```powershell
   docker compose config
   ```

4. **Konteynerləri İşə Salın:**
   ```powershell
   docker compose up -d --build
   ```

5. **Konteyner Vəziyyətini və Sağlamlıq Yoxlanışını (Healthcheck) İcra Edin:**
   ```powershell
   docker compose ps
   curl http://localhost:8081/health
   curl http://localhost:8082/health
   ```
   *(API `/health` verilənlər bazası bağlantısını da yoxlayaraq `Healthy` qaytarır. Admin `/health` proses liveness yoxlaması apararaq anonim icazə verir).*

6. **Konteynerləri Dayandırın:**
   ```powershell
   docker compose down
   ```

### Məlum Məhdudiyyətlər (Docker & CI):
* **`docker compose` bu layihənin inkişaf etdirildiyi maşında heç vaxt işə salınmayıb**, çünki orada Docker quraşdırılmayıb. `docker-compose.yml` və Dockerfile-lar yalnız oxunub və bir unit test faylın mövcudluğunu yoxlayır. İlk real `docker compose up` zamanı xəta çıxa bilər (healthcheck, image build, bir sətirlik `JAAS_PRIVATE_KEY`).
* `.github/workflows/ci.yml` GitHub Actions-da hələ işləməyib. Eyni addımlar (`dotnet build`, `dotnet test`) yalnız lokalda işlədilib.

---

## ⏱️ 5 Dəqiqəlik Canlı Müdafiə Ssenarisi

1. **Dəqiqə 0–1: Arxitektura və Təhlükəsiz Admin Paneli (Port 5089)**
   * `http://localhost:5089` açılır, Admin hesabı ilə daxil olunur.
   * Onion arxitekturası nümayiş etdirilir: Admin layihəsində `AppDbContext` yoxdur, bütün əməliyyatlar typed `IPragmaApiClient` ilə aparılır.
   * Kohortların idarə edilməsi, çəkilərin yoxlanışı (sum=100%), tələbə qeydiyyatı və ləğv edilmiş sertifikatların idarə edilməsi göstərilir.

2. **Dəqiqə 1–2: Müəllim Kabineti və Davamiyyət Jurnalı (Port 5298)**
   * `http://localhost:5298/portal/index.html` açılır, Development müəllim hesabı (`teacher@pragma.edu.az`) ilə daxil olunur.
   * Qrup jurnalı açılır: 7 günlük redaktə qaydası serverdə yoxlanılır (7 gündən köhnə tarixə yazmaq istədikdə 403 Forbidden).
   * Quiz sual bankı və fərdi imtahan təyinatı (Assignment) nümayiş etdirilir.

3. **Dəqiqə 2–3: Tələbə Tədris Təcrübəsi və Sokratik AI Köməkçi**
   * Tələbə `aytac@pragma.edu.az` ilə daxil olunur.
   * Sinema video pleyer, 90% baxış tərəqqisi, videonun saniyəsinə bağlanan ağıllı qeydlər göstərilir.
   * Google Gemini AI Mentor ilə dərs və kvizlər üzrə Sokratik metodla dialoq nümayiş etdirilir.

4. **Dəqiqə 3–4: Akademik Qiymətləndirmə və Yekun Bal (30/30/40)**
   * Yekun bal formulu: `Quiz ortalaması × 30% + Mini Layihə × 30% + Final Layihə × 40%`.
   * Final layihə təhvili (GitHub/canlı link), son təhvil müddətinin Asia/Baku vaxtı ilə serverdə yoxlanması.
   * Qiymətləndirmə bitənə qədər balın müvəqqəti (`IsProvisional=true`), yekunlaşdıqdan sonra rəsmi və yuvarlaqlaşdırılmış (`AwayFromZero`) olması göstərilir.

5. **Dəqiqə 4–5: İki Növ Sertifikat, İctimai Yoxlama və Excel İxracatı**
   * `ICertificateEligibilityPolicy` qərar cədvəli:
     * Bal ≥ 70.0 və qayıb ≤ limit: **Fəxri Diplom**
     * Bal < 70.0 və qayıb ≤ limit: **Dinləyici İştirak Sertifikatı**
     * Dropped (qayıb > limit): Sertifikat verilmir
   * Vektorlu QuestPDF diplomunun endirilməsi və `verify.html?code=...` ictimai səhifəsində təsdiqlənməsi (gizli ballar qorunur).
   * ClosedXML ilə 3 vərəqli rəsmi Excel dərəcə jurnalının (.xlsx) endirilməsi.

---

## 📌 Məlum Məhdudiyyətlər və Texniki Qeydlər

### Təhvil anında açıq qalan məhdudiyyətlər
Bunlar düzəldilməyib və ya yoxlanmayıb. Hər birinin yanında səbəbi və ya müvəqqəti yolu yazılıb.

| Məhdudiyyət | İzah / workaround |
| :--- | :--- |
| Docker yoxlanmayıb | `docker compose` heç vaxt işə salınmayıb (yuxarıdakı *Docker & CI* bölməsinə baxın). Etibarlı yol: Windows-da `dotnet run`. |
| Quraşdırma yalnız Windows üçündür | `scripts/setup-dev.ps1` PowerShell, baza isə SQL Server LocalDB tələb edir, `dotnet-ef` də lazımdır. macOS/Linux üçün yeganə yol Docker-dir, o da yoxlanmayıb. Workaround: istənilən SQL Server-ə `ConnectionStrings__DefaultConnection` verib `dotnet user-secrets` açarlarını əl ilə yazmaq. |
| UI CDN-dən yüklənir | Tailwind (`cdn.tailwindcss.com/3.4.17`), Alpine.js (`3.17.5`), Google Fonts və Admin üçün Bootstrap/Font Awesome internetdən gəlir. İnternetsiz mühitdə portal stilsiz və işləməz açılır. Müdafiədən əvvəl internet bağlantısını yoxlayın. |
| Backend xəta mətnləri yalnız AZ dilindədir | API `detail` mətnləri dilə görə dəyişmir. Portal tanıdığı kodları (`PROBLEM_CODE_KEYS`) tərcümə edir, qalanlarında EN/RU istifadəçi AZ mətn görür. Validasiya (model binding) mesajları AZ dilindədir. |
| `/api` və `/api/v1` qarışığı | `auth`, `account`, `announcements` və `notifications` `/api/v1/...` ünvanındadır, qalan controller-lər yalnız `/api/...` ünvanındadır. Frontend hər ünvanı düzgün çağırır, amma vahid versiyalama qaydası tam tətbiq olunmayıb. |
| Admin token yeniləmir | Admin MVC cookie-si şifrə ilə girişdəki JWT ilə eyni ömürdədir (120 dəq). Bu müddətdən sonra ilk API çağırışı login səhifəsinə yönləndirir, doldurulmuş forma itə bilər. Workaround: uzun iş əvvəli yenidən daxil olmaq. |
| docker-compose `Development` mühitindədir | Demo üçün qəsdəndir: Scalar açıqdır, `AllowDemoUpgrade` işləyir, SMTP verilməyibsə e-poçt mətni (təsdiq linki, OTP kodu) konteyner loguna yazılır. Production üçün `ASPNETCORE_ENVIRONMENT=Production` və real SMTP lazımdır. |
| Docker-də Google və SMTP | `GOOGLE_CLIENT_ID` və `SMTP_*` dəyişənləri `.env.example`-dədir, defolt boşdur. Boş qalsa Google düyməsi işləmir, şifrəsiz giriş kodu yalnız logda görünür. |
| Audit jurnalında IP yazılmır | `AuditLog.IpAddress` sahəsi var, amma servislər IP ötürmür, ona görə Admin audit siyahısında IP boşdur. |
| Quiz-siz dərsdə konsolda 404 | Player hər dərs üçün `GET /api/lessons/{id}/quiz` çağırır. Quiz yoxdursa API 404 qaytarır və brauzer konsolunda görünür. UI-a təsiri yoxdur. |
| JaaS açarları olmadan canlı dərs | Açıq `meet.jit.si` otağı yeni tabda açılır, səhifəyə daxil edilmir, moderator rolu JWT ilə verilmir. Ətraflı: *JaaS (8x8) konfiqurasiyası → JaaS açarı olmadıqda*. |
| Canlı səs/görüntü | İki cihazla real zəng heç vaxt sınanmayıb. Yalnız token, embed yüklənməsi və heartbeat yoxlanıb. |

* **Portlar və Xidmətlər (launchSettings.json ilə uyğun):**
  * **Pragma.API:** `https://localhost:7143` (HTTP: `http://localhost:5298`)
  * **Tələbə & Müəllim Portalı (SPA):** `https://localhost:7143/portal/index.html` (HTTP: `http://localhost:5298/portal/index.html`)
  * **Admin Panel (MVC):** `http://localhost:5089` (HTTPS: `https://localhost:7241`)

* **Pro Abunəlik və Pro Kurs Gating Qaydası (Rule 2c):**
  * Qeyri-Pro tələbə Pro kursa qeydiyyatdan (enroll) keçə bilməz (`403 Forbidden` / `Enrollment.ProRequired`).
  * Əvvəl yazılmış tələbənin Pro müddəti bitdikdə (`ProExpiresAtUtc < DateTime.UtcNow`), mövcud qeydiyyatı və təhsil tarixçəsi saxlanılır, lakin Pro kursun video linkləri, tam mətni və resursları abunəlik yenilənənə qədər server tərəfindən bağlanır (yalnız `IsPreview=true` dərsləri açıq qalır).
  * `POST /api/subscription/upgrade` server tərəfindən sabit 30 günlük Pro təyin edir və yalnız `Subscription:AllowDemoUpgrade=true` olduqda işləyir (Development-də default true, Production-da false).

* **Canlı Konfrans və Dərslər (Daily.co & Jitsi Avtomatik Seçim):**
  * **Daily.co İnteqrasiyası:** `Daily:ApiKey` olduqda Daily REST API və Prebuilt otaqları istifadə olunur (müəllim üçün sahibi/bulud qeydi, tələbə üçün dinləyici).
  * **Daily Bulud Qeydi:** Daily bulud qeydi və limitlər xarici xidmətin şərtlərindən asılıdır, daily.co qiymət səhifəsində yoxlayın (rəsmi sənəd: [Daily.co Documentation](https://docs.daily.co), yoxlama tarixi: Noyabr 2026). Əgər Daily hesabında ödənişli kredit/qeyd aktiv deyilsə və ya video qeyd hazır deyilsə, müəllim əl ilə xarici qeyd linki (YouTube, Vimeo, Google Drive) əlavə edir; UI-da qeyd olmayan halda "Qeyd hələ hazır deyil" göstərilir.
  * **Jitsi Meet Fallback:** `Daily:ApiKey` konfiqurasiya edilmədikdə sistem avtomatik Jitsi provayderinə keçir. Jitsi otaq adı təsadüfi və uzun (təxmin edilməz kriptoqrafik GUID şəkilçisi ilə) generasiya olunur. Jitsi-də bulud qeydi avtomatik deyil, qeyd linki müəllim tərəfindən əl ilə əlavə olunur.
  * **Giriş Pəncərəsi Qaydası:** Tələbələr iclasa yalnız həmin kohorta aktiv enrollment olduqda və dərs başlamazdan 10 dəqiqə əvvəl ilə dərs bitənə qədər olan pəncərədə daxil ola bilər (serverdə `LiveSession.OutsideWindow` ilə 403 bloklanır və `MeetingUrl` pəncərədən kənarda tələbələrə verilmir).

* **Süni İntellekt (AI Mentoru) və Rate Limiting:**
  * Provider seçimi (`Gemini`, `Local7B`, `Fallback`). Gemini açarı və ya Local7B əlçatmaz olduqda və ya `Provider = "Fallback"` olduqda akademik fallback cavabı qaytarır, çökmür, 15 saniyəlik timeout tətbiq olunur.
  * Prompt injection qorunması: istifadəçi sualı sistem təlimatından təcrid edilir və sistem qaydaları dəyişdirilə bilməz.
  * AI endpoint-i (`/api/ai/ask`) autentifikasiya tələb edir və dəqiqədə maksimum 15 sorğu rate limit (controller daxilində IMemoryCache) ilə qorunur. Program.cs-dəki `ai` siyasəti (30/dəq) hazırda heç bir endpoint-ə tətbiq olunmur.

* **Konfiqurasiya Açarları (Yalnız adlar, sirlər heç vaxt repozitoriyada saxlanılmır):**
  * `Subscription:AllowDemoUpgrade`
  * `Ai:Provider`
  * `Ai:Local7BEndpoint`
  * `Ai:Local7BModel`
  * `Daily:ApiKey`
  * `Ai:GeminiApiKey` (və ya `GEMINI_API_KEY`)
  * `Jwt:SecretKey`
  * `Seed:AdminPassword`
  * `Seed:DefaultPassword`

### Production SMTP və Təsdiq Linki Konfiqurasiyası (E-poçt Dəyişikliyi & OTP)
Production mühitində e-poçt təsdiq linklərinin (o cümlədən e-poçt dəyişikliyi və şifrəsiz giriş kodlarının) real ünvanlara çatması üçün aşağıdakı mühit dəyişənləri (`Environment Variables`) və ya `dotnet user-secrets` təyin edilməlidir (heç bir sirr repoya yazılmır):

| Mühit Dəyişəni (Env) | Konfiqurasiya Açarı | Təsvir / Nümunə |
| :--- | :--- | :--- |
| `Smtp__Host` | `Smtp:Host` | SMTP server ünvanı (məs. `smtp.gmail.com`) |
| `Smtp__Port` | `Smtp:Port` | TLS portu (default `587`) |
| `Smtp__User` | `Smtp:User` | SMTP istifadəçi adı / göndərən e-poçt |
| `Smtp__AppPassword` | `Smtp:AppPassword` | SMTP App Password / parol (`Smtp:Password` da dəstəklənir) |
| `Smtp__FromName` | `Smtp:FromName` | Göndərən adı (default `Pragma LMS`) |
| `Smtp__FromAddress` | `Smtp:FromAddress` | Göndərən ünvan (boşdursa `Smtp:User` istifadə olunur) |
| `App__PublicBaseUrl` | `App:PublicBaseUrl` | E-poçt təsdiq linklərinin əsas URL-i (məs. `https://lms.example.com`; təyin olunmadıqda `Certificates:PublicBaseUrl` istifadə edilir) |
| `Certificates__PublicBaseUrl` | `Certificates:PublicBaseUrl` | Sertifikat QR və ictimai doğrulama əsas URL-i (məs. `https://lms.example.com`) |

> [!NOTE]
> `Development` mühitində SMTP təyin edilmədikdə təsdiq linki konsola yazılır və xəbərdarlıq tipli uğurlu cavab qaytarılır. `Production` mühitində isə SMTP olmadan xəta (`Account.SmtpNotConfigured`) qaytarılır və heç bir təsdiq tokeni/linki loqlara yazılmır.

---

## 🏭 Production Quraşdırma və Təhvil Bələdçisi

`Production` mühitində sistem aşağıdakı sərt təhlükəsizlik siyasətləri ilə işləyir:
* **Demo seed tam qapalıdır:** `Seed:DemoData` və 6 demo hesab Production-da yaradılmır.
* **Giriş ekranları təmizdir:** Portal və Admin login səhifələrində heç bir demo doldurma düyməsi, default e-poçt və ya ipucu yoxdur.
* **Demo Pro upgrade qapalıdır:** `Subscription:AllowDemoUpgrade` Production-da `false`-dur (tələbə özü Pro aktivləşdirə bilməz; Pro abunəliyi Admin MVC paneldə **İstifadəçilər > Pro Ver** ilə təyin olunur).
* **Scalar / OpenAPI qapalıdır:** `/scalar` və `/openapi/v1.json` `404 Not Found` qaytarır.
* **Exception gizliliyi:** Gözlənilməz xətalar RFC 7807 `ProblemDetails` (`traceId`) qaytarır; stack trace gizlədilir.
* **HTTPS, HSTS və Reverse Proxy:** `ForwardedHeaders:Enabled=true` (`appsettings.Production.json`), `UseHsts()` və `UseHttpsRedirection()` aktivdir. Proxy-nin IP/şəbəkəsini `ForwardedHeaders__KnownProxies__0` və ya `ForwardedHeaders__KnownNetworks__0` ilə mütləq yazın (bax: «Rate limit qaydaları»).
* **Sağlamlıq yoxlanışı:** API `/health` (DB yoxlaması ilə) və Admin `/health` `200 OK` qaytarır.

### 1. Məcburi Mühit Dəyişənləri (`Environment Variables`)

| Dəyişən | Məcburi | Təsvir |
| :--- | :---: | :--- |
| `ASPNETCORE_ENVIRONMENT` | Bəli | `Production` təyin edilməlidir |
| `ConnectionStrings__DefaultConnection` | Bəli | Production SQL Server bağlantı sətri |
| `Jwt__SecretKey` | Bəli | Minimum 32 simvolluq kriptoqrafik açar (`CHANGE_ME_*` / yer tutucular tətbiqi dayandırır) |
| `Cors__AllowedOrigins__0` (və ya `AllowedOrigins__0`) | Bəli | İcazəli frontend / Admin MVC origin-ləri (məs. `https://admin.example.com`) |
| `AdminPanel__Url` | Tövsiyə | Admin MVC panelinin ictimai URL-i |
| `BOOTSTRAP_ADMIN_EMAIL` | Opsional (İlk Admin) | Boş bazada sistemdə **heç bir Admin yoxdursa** bir dəfə ilk Admin hesabını yaradır |
| `BOOTSTRAP_ADMIN_PASSWORD` | Opsional (İlk Admin) | İlk Admin parolu (**minimum 12 simvol** + şifrə siyasəti; defoltu yoxdur, loqa yazılmır) |
| `Subscription__AllowDemoUpgrade` | Xeyr | Production-da default `false` qalmalıdır |
| `ApiSettings__BaseUrl` *(Admin MVC)* | Bəli | `Pragma.Admin` konteynerinin `Pragma.API`-yə çatacağı ünvan (məs. `http://pragma-api:8080/api/`) |

> [!IMPORTANT]
> **İlk Admin Bootstrap Qaydası:** `BOOTSTRAP_ADMIN_EMAIL` və `BOOTSTRAP_ADMIN_PASSWORD` yalnız verilənlər bazasında **heç bir `Admin` istifadəçi olmadıqda** tətbiqin başlanğıcında **bir dəfə** Admin yaradır. İlk Admin yarandıqdan və ya yeni müəllim/admin əlavə edildikdən sonra bu dəyişənləri mühitdən silməyiniz tövsiyə olunur.

### 2. Docker Compose ilə Production Başlatma
1. `.env` faylını real istehsal sirləri ilə hazırlayın (git-ə əlavə etməyin) və `ASPNETCORE_ENVIRONMENT=Production`, `SEED_DEMO_DATA=false`, `ALLOW_DEMO_UPGRADE=false` dəyərlərini təmin edin.
2. Konteynerləri qaldırın:
   ```powershell
   docker compose up -d --build
   ```
3. İşlək vəziyyəti yoxlayın:
   ```powershell
   curl https://localhost/health
   ```

---

## 🛠️ Avtomatlaşdırılmış Yoxlama Skriptləri

Layihənin keyfiyyət və təhlükəsizlik standartlarını yoxlamaq üçün iki PowerShell skripti təqdim olunur:

1. **Sirr Təhlükəsizliyi Skripti (`scripts/verify-secrets.ps1`):**
   * **Nəyi yoxlayır:** `.env` faylının git-də olmamasını, repozitoriyada private key-lərin olmamasını, `appsettings*.json` fayllarında hardcoded JWT açarı və ya SQL parolunun olmamasını, `docker-compose.yml`-də gizli parolların olmamasını, `scripts/` və `wwwroot/portal/` daxilində JWT token və ya Google API açarının sızmadığını yoxlayır.
   * **Necə işlədilir:**
     ```powershell
     powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-secrets.ps1
     ```

2. **Frontend və i18n Audit Skripti (`scripts/verify-frontend.ps1`):**
   * **Nəyi yoxlayır:** `node --check` ilə portalın bütün JavaScript fayllarının və inline script bloklarının sintaktik düzgünlüyünü, `az.js`, `en.js`, `ru.js` dilləri arasında 100% açar simmetriyasını, portal daxilində çağırılan bütün `t('...')` açarlarının hər 3 dildə mövcudluğunu, və Alpine.js `pragmaApp` vəziyyət dəyişənlərinin ilkin təyinatını yoxlayır. Açar uyğunsuzluğu olduqda sıfırdan fərqli çıxış kodu (`exit 1`) ilə dayanır.
   * **Necə işlədilir:**
     ```powershell
     powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-frontend.ps1
     ```


---

## 📖 API Sənədləşdirməsi (Scalar OpenAPI v1)

API-nin bütün endpoint-ləri, təhlükəsizlik tələbləri, DTO modelləri və RFC 7807 ProblemDetails xəta cavabları **Scalar** interfeysi ilə interaktiv sənədləşdirilmişdir:

* **İnteraktiv Scalar UI:** `https://localhost:7143/scalar` və ya `https://localhost:7143/docs` (avtomatik `/scalar/v1`-ə yönləndirir).
* **OpenAPI 3.1 JSON Şeması:** `https://localhost:7143/openapi/v1.json`.
* **Təhlükəsizlik:** Scalar interfeysində sağ üstdəki **Authorize** düyməsinə klikləyərək JWT Bearer token daxil etmək və qorunan endpoint-ləri sınaqdan keçirmək mümkündür.
* **Production Mühafizəsi:** Production mühitində daxili sistem məlumatlarının sızmaması üçün `/scalar` və `/openapi/v1.json` marşrutları avtomatik deaktiv edilir və `404 Not Found` qaytarır (`CorsAndScalarEnvironmentTests` ilə zəmanət verilir).

---

## 🎯 Müdafiə Ssenariləri və Nümayiş Bələdçisi (Code Academy Final Defense Guide)

Müdafiə zamanı münsiflər heyətinə layihənin bütün güclü tərəflərini ardıcıl nümayiş etdirmək üçün hazırlanmış addım-addım ssenari:

### 1. Demo Hesablar (YALNIZ Development və Sınaq Mühiti)

> [!WARNING]
> Aşağıdakı hesablar və standart parollar **YALNIZ `Development` və `Testing` mühitində** nümayiş və test məqsədilə təyin edilmişdir. `Production` mühitində demo istifadəçilər qətiyyən yaradılmır, sistem boş bazada real idarəçi qeydiyyatı ilə başlayır və bütün parollar güclü mühit dəyişənləri və ya Cloud Secret anbarı ilə qorunur (`ProductionEnvironment_DoesNotSeedDemoAccounts_LoginFails` inteqrasiya testi ilə təsdiqlənmişdir).

| Rol | E-poçt | Parol | Təyinatı |
| :--- | :--- | :--- | :--- |
| **SuperAdmin** | `admin@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Admin parol | İnzibatçı idarə paneli, istifadəçi və rol təyini, sistem auditi, bal düzəlişi |
| **Müəllim** | `teacher@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol | Kohort jurnalı, davamiyyət qeydi, canlı dərslərin planlaşdırılması |
| **Təlimçi** | `instructor@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol | Kurs və tədris modullarının, video dərslərin və kvizlərin idarəsi |
| **Tələbə 1 (Pro)** | `aytac@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol | Pro kurslar, Sokratik AI köməkçi, Diplom sertifikatı sahibi (Aytac) |
| **Tələbə 2** | `leyla@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol | Standart tələbə, Dərsdə iştirak sertifikatı (Leyla) |
| **Tələbə 3** | `ali@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol | Davamiyyət limiti aşılmış tələbə (Dropped statusu nümayişi üçün) |
| **Canlı dərs müəllimi** | `live.teacher@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol (`Seed:DefaultPassword`) | «LIVE-DEMO» qrupunda indi + 10 dəqiqəyə planlanmış canlı dərsi başladır, davamiyyət yazır |
| **Canlı dərs tələbəsi** | `xanimana@pragma.edu.az` | `setup-dev.ps1` ilə təyin etdiyiniz Default parol (`Seed:DefaultPassword`) | Qrup səhifəsindən canlı dərsə qoşulur |

> [!TIP]
> **Canlı dərsin yoxlanışı:** (1) `live.teacher@pragma.edu.az` ilə daxil olun, «LIVE-DEMO: Canlı dərs yoxlaması» qrupunda planlanmış dərsi başladın. (2) Başqa brauzerdə `xanimana@pragma.edu.az` ilə daxil olub qrup səhifəsindən dərsə qoşulun. (3) Müəllim davamiyyəti yazır. Dərs vaxtı hər seed işə düşəndə (tətbiq yenidən başladılanda) *indi + 10 dəqiqə* olaraq yenilənir, dublikat yaranmır.

### 2. Canlı Nümayiş Addımları (Münsiflər Heyəti Üçün)

1. **Giriş və Təhlükəsizlik:**
   * `/portal/login.html` səhifəsində e-poçt və şifrə, Google Sign-In və ya e-poçtla şifrəsiz kodla (magic link) daxil olun.
   * Şəbəkə tabında (Network) JWT access token və HTTP-only refresh token dövriyyəsini (rotation) göstərin.
2. **Tələbə Təcrübəsi & Kurs Kataloqu:**
   * Kurs axtarışını, kateqoriya və Pro/Pulsuz filtrlərini nümayiş etdirin.
   * Pro olmayan istifadəçi üçün Pro kursun video və dərs materiallarının necə bloklandığını (`403 Forbidden` / `IsProOnly`), demo upgrade düyməsi ilə Pro-ya necə keçildiyini göstərin.
   * Video pleyerdə YouTube 90% tərəqqi izləməsini, avtomatik dərs tamamlanmasını və qeydlər (Smart Notes) modulunu göstərin.
3. **Qlobal Sokratik AI Mentoru:**
   * Sol alt küncdəki AI vidcetini açın. Tələbə dərslər, bal düsturu və ya texniki mövzuda sual verdikdə Sokratik tərzdə yönləndirici ipucu verdiyini və prompt injection cəhdlərini blokladığını nümayiş etdirin.
4. **Akademik Qiymətləndirmə (30/30/40 Qaydası):**
   * Müəllim kimi daxil olun (`teacher@pragma.edu.az`).
   * "CS-2026-FINAL" kohortunda tələbələrin Kviz ortalamasını (30%), Mini layihə balını (30%) və Final layihə balını (40%) nümayiş etdirin.
   * Final bitmə tarixi keçdikdə təqdim olunmayan layihəyə avtomatik 0 yazıldığını göstərin.
5. **Davamiyyət və 7 Gün Qaydası:**
   * Müəllim panelində davamiyyət cədvəlini açın: `Present`, `Absent`, `Excused`, `Late`.
   * Hər 3 gecikmənin 1 qayıb sayıldığını, 4-cü qayıbda xəbərdarlıq çıxdığını və 6-dan çox olduqda statusun `Dropped` olduğunu göstərin.
   * Müəllimin yalnız son 7 gün ərzində dəyişiklik edə bildiyini, 7 gündən sonra yalnız Adminin hüququ olduğunu vurğulayın.
6. **İki Növ Vektorlu Sertifikat (QuestPDF) & İctimai Doğrulama:**
   * Yekun bal $\ge 70.0$ olan tələbə üçün qızılı zolaqlı **Diplom** (`CertificateType.Diploma`), bal $< 70.0$ olan tələbə üçün göy rəngli **İştirak Sertifikatı** (`CertificateType.Attendance`) generasiya olunduğunu göstərin.
   * Sertifikat üzərindəki unikal kodu və QR kodu `/verify/{code}` səhifəsində yoxlayın.
7. **Excel Dərəcə Jurnalı İxracı (ClosedXML):**
   * Kohort jurnalında "Excel İxrac" düyməsinə klikləyin. Yüklənən `.xlsx` faylında 3 ayrı vərəqi (Qiymətlər, Davamiyyət, Xülasə) və Formula Injection qorumasını göstərin.
8. **Müstəqil MVC Admin Paneli:**
   * `http://localhost:5089` portunda çalışan MVC panelinə `admin@pragma.edu.az` ilə daxil olun.
   * Birbaşa bazaya toxunmadan yalnız API-yə `IPragmaApiClient` vasitəsilə qoşulduğunu, istifadəçilərin idarəsini, rol təyinatını və sistem audit loqlarını nümayiş etdirin.
9. **DevOps və Mühəndislik Keyfiyyəti:**
   * Multi-stage Docker konteynerlərini, `docker-compose up` ilə asan ayağa qalxmasını, GitHub Actions CI və bütün testlərin (`dotnet test` ilə yoxlayın) 100% yaşıl keçməsini göstərin.

---

## 📄 Lisenziya və Müəlliflik Hüququ

Bu layihə Code Academy Final Layihəsi (#20) çərçivəsində təhsil və nümayiş məqsədləri üçün hazırlanmışdır.  
Bütün hüquqlar qorunur © 2026 **Pragma LMS**.
