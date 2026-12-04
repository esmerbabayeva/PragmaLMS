# Pragma LMS — Ehtiyat Fəaliyyət Planı (Defense Fallback Plan)
**Code Academy Final Layihəsi #20 · 30 Noyabr 2026**

Canlı layihə müdafiəsi zamanı yarana biləcək fors-major hallarda (internet kəsintisi, xarici API kvota məhdudiyyətləri, üçüncü tərəf xidmətlərinin dayanması) nümayişin fasiləsizliyini təmin etmək üçün hazırlanmış əməliyyat planı.

---

## 🚨 Ssenari 1: Zalda İnternet Əlaqəsinin Kəsilməsi (100% Offline Rejim)

### Risk
Təqdimat otağında Wi-Fi şəbəkəsinin çökməsi və ya DNS problemləri.

### Əvvəlcədən Görülmüş Hazırlıq
1. **Lokal İcra:** Pragma LMS xarici bulud asılılığı olmadan tamamilə `localhost` üzərində işləyir:
   - Backend API: `http://localhost:5000` (Kestrel)
   - MVC Admin Paneli: `http://localhost:5089` (Kestrel)
   - Tələbə/Müəllim Portalı: `http://localhost:5000/portal/index.html` (Static Web Assets)
2. **Lokal Verilənlər Bazası:** `UseInMemoryDatabase=true` və ya lokal SQL Server Express / LocalDB istifadə olunur. İnternet tələb olunmur.
3. **Frontend CDN Keşi:** Tailwind CSS və Alpine.js kitabxanaları ya lokal keşilənmişdir, ya da statik skript kimi xidmət edir.

### Əməliyyat Addımları
```powershell
# 1. API-ni lokal in-memory bazası ilə işə salın:
$env:UseInMemoryDatabase="true"
$env:ASPNETCORE_ENVIRONMENT="Development"
dotnet run --project src/Pragma.API/Pragma.API.csproj

# 2. İkinci terminalda Admin panelini qaldırın:
dotnet run --project src/Pragma.Admin/Pragma.Admin.csproj

# 3. Brauzerdə http://localhost:5000/portal/login.html ünvanına daxil olun.
```

---

## 🤖 Ssenari 2: Google Gemini AI Açarı İşləməzsə və ya Kvota Bitərsə

### Risk
Google Cloud Gemini 2.5 Flash API açarının bloklanması, sorğu kvotasının aşılması (`429 Quota Exceeded`) və ya Google xidmətlərinə çıxışın məhdudlaşdırılması.

### Həll və Fallback Mexanizmi
1. **Lokal 7B Modeli (Ollama Fallback):**
   - Noutbukda Ollama quraşdırılıb və `qwen2.5:7b` və ya `mistral:7b` modeli lokal olaraq yüklənib.
   - Sistem `appsettings.json` daxilində `Ai:Provider=Local7B` tənzimləməsinə dərhal keçə bilir (`http://localhost:11434`).
2. **Deterministik Fallback Rejimi:**
   - Əgər xarici AI serveri ümumiyyətlə əlçatmaz olarsa, `AiMentorService` sistem xətası vermir! Əvəzində daxili akademik bilik bazasına əsaslanaraq tələbənin sualını təhlil edir və Sokratik tərzdə müvafiq qayda ipucunu qaytarır (Məs: 30/30/40 bal düsturu, davamiyyət limitləri).
3. **Münsiflərə Təqdimat Mesajı:**
   > *"Sistemimiz xarici AI xidmətindən asılılığı aradan qaldırmaq üçün avtomatik lokal fallback arxitekturasına malikdir. Xarici internet və ya açar olmasa belə, lokal Sokratik məntiq dərslər üzrə tələbəni istiqamətləndirməyə davam edir."*

---

## 📹 Ssenari 3: Video Konfrans (Daily.co / Jitsi) Əlaqə Xətası

### Risk
Video otağının açılmaması, veb-kamera icazəsinin verilməməsi və ya Daily.co API açarının olmaması.

### Həll və Fallback Mexanizmi
1. **Avtomatik Platforma Seçimi:**
   - Sistemdə `Daily:ApiKey` olmadıqda backend heç bir xəta atmır; avtomatik olaraq açıq mənbəli `Jitsi Meet` protokoluna keçid edir və otaq linkini təyin edir.
2. **Offline Arxiv Rejimi:**
   - Canlı video axını tələb olunmazsa, "CS-2026-FINAL" kohortunda əvvəlcədən seed edilmiş 2 real keçmiş dərs arxivi nümayiş etdirilir:
     - *"Onion Architecture və Clean Code seminarı"*
     - *"Final layihə təqdimatı və kod analizi"*
   - Hər iki dərs üzrə qeydə alınmış video materialı dərhal pleyerdə açılır.

---

## 📸 Ssenari 4: Brauzer və ya UI Qəzası (Ehtiyat Ekran Görüntüləri & Video)

### Risk
Təqdimat zamanı noutbukun donması və ya brauzer keşinin pozulması.

### Ehtiyat Materiallar
1. **Hazır Ekran Görüntüləri:**
   - `docs/defense/screenshots/` qovluğunda sistemin 9 addımının hər birinə aid aydın, yüksək keyfiyyətli ekran görüntüləri yerləşdirilib:
     - `01-login-and-roles.png`
     - `02-course-catalog-and-player.png`
     - `03-socratic-ai-widget.png`
     - `04-academic-grades-30-30-40.png`
     - `05-attendance-matrix-and-dropped.png`
     - `06-questpdf-diploma-and-verify.png`
     - `07-closedxml-excel-journal.png`
     - `08-live-sessions-archive.png`
     - `09-mvc-admin-panel.png`
2. **Qeydə Alınmış Nümayiş Videosu:**
   - Layihənin 9 addımlı tam axınını əks etdirən 5 dəqiqəlik ehtiyat MP4 video faylı lokal diskdə saxlanılır.

---

## ⚡ Fors-Major Fəaliyyət Xülasəsi
| Problem | Ehtiyat Addım | Müddət |
| :--- | :--- | :--- |
| **Wi-Fi kəsildi** | `UseInMemoryDatabase=true` ilə localhost-da davam et | 10 saniyə |
| **Gemini AI işləmədi** | Daxili Sokratik Fallback cavablarını göstər | 0 saniyə (Avtomatik) |
| **Daily.co otağı açılmadı** | Jitsi Meet və ya Video Arxivlərini göstər | 5 saniyə |
| **Admin paneli açılmadı** | API Swagger/Scalar və ya cURL ilə eyni əməliyyatı göstər | 15 saniyə |
| **Noutbuk söndü** | GitHub repozitoriyası və ehtiyat slaydlar üzərindən davam et | 1 dəqiqə |
