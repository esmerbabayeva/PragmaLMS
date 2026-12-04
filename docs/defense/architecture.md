# Pragma LMS — Sistem Arxitekturası və Qat Diaqramları (Architecture)
**Code Academy Final Layihəsi #20 · Onion Architecture · .NET 10**

Pragma LMS təhsil platforması yüksək dərəcədə parçalanmış, sınaqdan keçirilə bilən (testable) və texnologiyadan asılı olmayan Onion Architecture (Təmiz Arxitektura) prinsipləri əsasında layihələndirilmişdir.

---

## 🏛️ 1. Onion Architecture Qat Diaqramı

Bütün asılılıqlar yalnız daxilə doğru yönəlir (Dependency Inversion Principle). Xarici qatlar daxili qatları tanıyır, lakin daxili qatlar (Domain, Application) xarici texnologiyalardan xəbərsizdir.

```mermaid
graph TD
    subgraph UI_And_Clients["Təqdimat Qatı (Presentation & Clients)"]
        SPA["Alpine.js + Tailwind Portal<br/>(Tələbə & Müəllim SPA)"]
        AdminMVC["ASP.NET Core MVC Admin<br/>(Port 5089, Typed ApiClient)"]
        Scalar["Scalar / OpenAPI v1<br/>(/scalar/v1 İnteraktiv Docs)"]
    end

    subgraph API_Layer["API Qatı (Pragma.API)"]
        Controllers["Controllers (152 Paths, 188 Ops)"]
        Middlewares["Exception & ProblemDetails Middleware"]
        AuthFilter["JWT & Policy Authorization Filters"]
    end

    subgraph Application_Layer["Tətbiq Qatı (Pragma.Application)"]
        AppServices["Services (AcademicGrade, Attendance, Course)"]
        DTOs["DTOs & ViewModels"]
        Validators["FluentValidation Qaydaları"]
        AppInterfaces["Interfaces (IAppDbContext, ICertificateGenerator, IExcelExporter)"]
    end

    subgraph Infrastructure_Layer["İnfrastruktur Qatı (Pragma.Infrastructure)"]
        EFCore["EF Core 10 (SQL Server & In-Memory)"]
        QuestPDF["QuestPDF Vektorlu PDF Mühərriki"]
        ClosedXML["ClosedXML 3 Vərəqli Excel İxracı"]
        GeminiAi["Google Gemini & Local 7B AI"]
        Identity["ASP.NET Core Identity & TokenService"]
    end

    subgraph Domain_Layer["Domen Nüvəsi (Pragma.Domain)"]
        Entities["POCO Entities (BaseEntity, Course, Cohort, etc.)"]
        Enums["Akademik Enum-lar (Status, CertificateType)"]
        BizRules["Biznes Qaydaları & Validasiya Sabitləri"]
    end

    SPA --> Controllers
    AdminMVC --> Controllers
    Scalar --> Controllers
    Controllers --> AppServices
    Controllers --> AppInterfaces
    AppServices --> Domain_Layer
    AppServices --> AppInterfaces
    Infrastructure_Layer --> AppInterfaces
    Infrastructure_Layer --> Domain_Layer
    API_Layer --> Infrastructure_Layer
```

---

## 🔐 2. Autentifikasiya və Token Dövriyyəsi Axını (JWT & Refresh Rotation)

Sistem qısaömürlü `AccessToken` və təkrar istifadəsi qadağan olan fırlanan `RefreshToken` (Rotation) mexanizmindən istifadə edir.

```mermaid
sequenceDiagram
    autonumber
    actor User as Tələbə / Müəllim
    participant Browser as Alpine.js Brauzer
    participant API as Pragma.API (AuthController)
    participant TokenSvc as TokenService
    participant DB as SQL Server (PragmaDbContext)

    User->>Browser: Email və Şifrə daxil edir
    Browser->>API: POST /api/auth/login (LoginRequestDto)
    API->>DB: İstifadəçi və Şifrəni yoxlayır
    API->>TokenSvc: GenerateJwtTokenAsync(user, roles)
    TokenSvc-->>API: AccessToken (15 dəqiqə), RefreshToken (7 gün)
    API->>DB: RefreshToken qeyd edir (Hash, ExpiryUtc, IsRevoked=false)
    API-->>Browser: 200 OK + Body: AccessToken + Set-Cookie: RefreshToken (HttpOnly)
    Browser->>Browser: AccessToken yaddaşda (Alpine state) saxlanılır

    Note over Browser, API: 15 dəqiqə sonra AccessToken müddəti bitir
    Browser->>API: GET /api/courses (Expired Token)
    API-->>Browser: 401 Unauthorized

    Browser->>API: POST /api/auth/refresh (Cookie: RefreshToken)
    API->>DB: Mövcud RefreshToken-i tapır və yoxlayır
    alt Token düzgündür və ləğv edilməyib
        API->>DB: Köhnə RefreshToken: IsRevoked = true, ReplacedBy = YeniToken
        API->>TokenSvc: Yeni AccessToken və Yeni RefreshToken yaradır
        API->>DB: Yeni RefreshToken-i bazaya yazır
        API-->>Browser: 200 OK (Yeni AccessToken + Yeni HttpOnly Cookie)
    else Token artıq ləğv edilibsə (Hücum cəhdi)
        API->>DB: Təhlükəsizlik qaydası: İstifadəçinin BÜTÜN seanslarını ləğv et!
        API-->>Browser: 401 Unauthorized (Dərhal çıxış etdirilir)
    end
```

---

## 🎓 3. Akademik Qiymətləndirmə və Sertifikat Qərarı Axını

Kohort kurslarında yekun akademik bal və sertifikat hüququ server tərəfindən vahid `ICertificateEligibilityPolicy` siyasəti ilə idarə olunur.

```mermaid
flowchart TD
    Start(["Kohortun Bitirilməsi / Qiymətləndirmə"]) --> CalcQuizzes["1. Bütün Kviz Cəhdlərinin Ən Yaxşı Nəticələrinin Ortalaması (QuizAvg)"]
    CalcQuizzes --> CalcAbsence["2. Davamiyyət Hesabı: Absent + floor(Late / 3)"]
    CalcAbsence --> CheckDropped{"Hesablanan Qayıb > MaxAbsenceLimit (6)?"}

    CheckDropped -- Bəli --> DroppedStatus["Tələbə Statusu: Dropped<br/>(Xaric edilib)"]
    DroppedStatus --> NoCert["❌ Sertifikat Verilmir"]

    CheckDropped -- Xeyr --> CheckScores["3. Mini Layihə və Final Ballarının Yoxlanışı"]
    CheckScores --> HasFinal{"Final Qiymətləndirilib?"}

    HasFinal -- Xeyr --> Provisional["Müvəqqəti Bal Hesabı (IsProvisional=true)"]
    Provisional --> PendingCert["⏳ Sertifikat Qərarı: Pending"]

    HasFinal -- Bəli --> FinalFormula["Yekun Bal = (QuizAvg × 30%) + (Mini × 30%) + (Final × 40%)<br/>(MidpointRounding.AwayFromZero, 1 onluq)"]
    FinalFormula --> ScoreThreshold{"Yekun Bal ≥ 70.0?"}

    ScoreThreshold -- Bəli --> DiplomaCert["🎖️ QuestPDF DİPLOM Sertifikatı<br/>(CertificateType.Diploma, Qızılı Çərçivə)"]
    ScoreThreshold -- Xeyr --> AttendCert["📜 QuestPDF İŞTİRAK Sertifikatı<br/>(CertificateType.Attendance, Göy Çərçivə)"]

    DiplomaCert --> PublicVerify["İctimai QR Kod və Doğrulama Linki (/verify/{code})"]
    AttendCert --> PublicVerify
```
