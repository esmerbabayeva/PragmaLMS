# Pragma LMS — Sabahkı iş üçün prompt (3 Dekabr 2026)

> Bu mətni olduğu kimi yeni söhbətə yapışdır. Təhvil: **4 Dekabr, 20:00**.

---

## Kontekst və qaydalar

Sən Pragma LMS-də işləyən senior .NET mühəndisisən. Əvvəl `AGENTS.md`-ni oxu və ona tam əməl et.

- Onion arxitekturası. `Result<T>`, RFC 7807 ProblemDetails, FluentValidation.
- Hər yerdə `CancellationToken`.
- AZ/EN/RU i18n açarları, Dark/Light, mobil uyğunluq.
- `dotnet build` 0 xəta və 0 yeni xəbərdarlıqla bitməlidir. Unit və inteqrasiya testləri yaşıl olmalıdır.
- `index.html` təxminən 900 KB-dır. **Onu bütöv oxuma**, yalnız grep və hissə-hissə oxu.
- Yeni NuGet/npm paketi əlavə etmə. `JitsiLiveRoomProvider`-ə və JWT generasiyasına toxunma.
- Sirləri çap etmə. `dotnet user-secrets list` istifadə etmə, açarı faylda yazma.
- Testlər yalnız ayrıca test bazasında işləsin. Real `PragmaLMS_Db` bazasını dəyişmə.
- Testləri yumşaltma. Video ID, URL və ya fakt uydurma.
- **«İşləyir, təsdiq edirəm» demədən `git commit` və `git push` ETMƏ.**
- Commit etməzdən əvvəl hansı branch-da olduğunu yoxla.
- Mövcud vəziyyət: branch `feature/stage-1-registration-xp-avatar` (`9ec234e` üzərində). Mərhələ 1–4 işləri **commit olunmayıb**, hamısı working tree-dədir. Bu işləri silmə, üzərinə əlavə et.

Hər maddə üçün dövr belədir:
1. Qısa plan yaz.
2. Kodu yaz.
3. Build et və testləri işlət.
4. Hesabat ver: AGENTS.md §1.4 formatında, Azərbaycan dilində.

İş planının sonunda P0/P1/P2 sırası ilə hesabat ver və təklif olunan commit mesajlarını yaz.

---

## Görüləcək işlər

### 1. [P0] Yeni hesabda XP əvvəl 0, bir az sonra 20 olur

**Simptom:** Yeni tələbə (Morena Watts) Frontend kursuna yazılıb, tərəqqi 0%-dir. Dashboard əvvəl **0 XP** göstərir, bir neçə saniyə sonra **1 streak / 20 XP / 0 nişan** olur.

**Artıq bilinənlər:**
- `GetMyStatsAsync` artıq yalnız oxuyur. İnteqrasiya testi `NewStudent_ParallelStatsReads_DoNotCreateStreakOrXp` yaşıldır.
- XP yalnız `GamificationService.RecordActivityAsync`-də yazılır. İlk fəaliyyət 10 XP verir, eyni gündə sonrakı hər fəaliyyət +5 verir. Yəni 20 = 10 + 5 + 5, deməli `RecordActivityAsync` **3 dəfə** çağırılır.
- Bu metodu çağıran yerlər:
  - `LearningProgressService` (video mövqeyi təxminən sətir 102, toggle təxminən sətir 168)
  - `QuizService` (təxminən sətir 470)
- 0 nişan olması onu göstərir ki, dərs `IsCompleted` olmayıb. Əks halda «İlk Addım» nişanı veriləcəkdi.

**Nə etməli:**
1. Ayrıca test bazasında Playwright ilə (`%TEMP%\pragma-e2e`) yeni hesab aç. Kursa yazıl, dashboard-u aç. Bütün şəbəkə sorğularını loq et və `my-stats` cavabını hər sorğudan sonra yoxla. Hansı sorğu XP-ni artırır, onu tap.
2. Bunları da yoxla:
   - Visual Studio Debug prosesi köhnə DLL ilə işləyirmi (hot reload)?
   - Başqa bir yol `RecordActivityAsync` çağırırmı (enroll, AI, video-position)?
   - `DurationSeconds = 0` olanda `firstCompletion` necə davranır?
3. Kök səbəbi düzəlt. Unit və inteqrasiya testi əlavə et: **yeni hesab heç bir dərsi tamamlamadan 0 XP-də qalmalıdır**.

### 2. [P0] AI Mentor xəta qaytarır və düzgün cavab vermir

**Simptom:** Qlobal AI vidcetində hər sual, məsələn «How is the final grade calculated?», bu cavabı qaytarır: «Təəssüf ki, sorğunu emal edərkən xəta baş verdi». Cavab gələndə də düzgün olmur.

**Nə etməli:**
1. Serilog loqlarında səbəbi tap: Gemini açarı, model adı, kvota, timeout, JSON parse. Açarı çap etmə.
2. Qlobal köməkçinin kontekstini real qaydalarla qur (AGENTS.md §3):
   - Yekun bal 30/30/40-dır və cohort çəkiləri istifadə olunur.
   - Qayıb = Absent + floor(Late / ratio). Limit 6-dır, 4-cü qayıbda xəbərdarlıq gedir.
   - Diplom ≥ 70.0 + limit daxilində qayıb, Attendance < 70.0, Dropped olanlara sertifikat verilmir.
   - Tələbənin öz real məlumatlarını da əlavə et: qrupu, cədvəli, qayıbları, balları.
3. Xəta olanda istifadəçiyə mənalı mesaj göstər. Uğursuz sorğu kvotadan çıxmasın (`Refund` artıq var).
4. Testlər: kontekst qurucusu üçün unit test, AI xəta verəndə 4xx/5xx ProblemDetails qayıtdığı üçün inteqrasiya testi.

### 3. [P0] Quiz zamanı AI bağlı olsun

1. Tələbə quiz həll edərkən AI açılmasın:
   - qlobal AI vidceti gizlənsin;
   - pleyerdəki «AI Mentor» tabı bağlansın.
2. Server tərəfində də qoruma olsun. Tələbənin aktiv quiz sessiyası varsa, `POST /api/ai/ask` və `POST /api/lessons/{id}/ai-ask` 403 ProblemDetails qaytarsın (`Ai.BlockedDuringQuiz`).
3. **Qərar (istifadəçi təsdiqləyib):** «Sokratik ipucu» da quiz zamanı **bağlıdır**.
   - `GET /api/quizzes/{id}/questions/{qid}/hint` tələbəyə 403 `Ai.BlockedDuringQuiz` qaytarsın.
   - Pleyerdə ipucu düyməsi gizlənsin.
   - Tab adı «Test & Sokratik İpucu» olaraq qalmasın, «Test» olsun (AZ/EN/RU).

### 4. [P1] Şifrə 3 dəfə səhv yazılanda 30 saniyəlik gözləmə

1. ASP.NET Identity lockout ayarları: `MaxFailedAccessAttempts = 3`, `DefaultLockoutTimeSpan = 30 san`, `AllowedForNewUsers = true`. Login-də `lockoutOnFailure: true` olsun.
2. Cavablar:
   - 1-ci və 2-ci səhv cəhddə 401 qayıtsın və qalan cəhd sayı göstərilsin.
   - 3-cü səhvdə 429 (və ya 423) ProblemDetails qayıtsın, `retryAfterSeconds` sahəsi ilə. Kod: `Auth.LockedOut`.
3. Doğru şifrə ilə uğurlu girişdən sonra sayğac sıfırlansın.
4. UI (`login.html`, Admin MVC login):
   - xəbərdarlıq mesajı göstərilsin;
   - 30 saniyəlik geri sayım olsun;
   - bu müddətdə düymə deaktiv olsun.
   - Mətnlər AZ/EN/RU olsun.
5. Testlər: unit (lockout siyasəti) və inteqrasiya (3 səhv cəhd → kilid, 30 san sonra açılır; vaxtı test üçün qısalt).

### 5. [P1] Kurs bitəndə Gmail-ə təbrik məktubu

1. Kurs ilk dəfə tamamlananda bir dəfə e-poçt göndər:
   - SelfPaced kursda: `Enrollment.IsCompleted` ilk dəfə `true` olanda.
   - Cohort kursunda: sertifikat verilənda.
   - Mövcud `IEmailSender`/SMTP servisindən istifadə et.
2. Təkrar göndərilməsin. Bunun üçün bayraq və ya `CompletionEmailSentUtc` sahəsi saxla; lazım olsa miqrasiya et.
3. Məktubun mətni AZ/EN/RU olsun, istifadəçinin seçdiyi dilə görə göndərilsin. İçində bunlar olsun:
   - kursun adı;
   - sertifikat növü;
   - `/verify/{code}` linki.
4. SMTP xətası tamamlanmanı pozmasın: xəta loqlansın, amma kurs tamamlanmış qalsın.
5. Testlər: e-poçt bir dəfə gedir; təkrar tamamlamada getmir.

### 6. [P1] İki növ kurs: qiymətləndirmə qaydaları

**Cohort (müəllim qrupla canlı keçir):** Mövcud diplom/sertifikat siyasəti dəyişmir (AGENTS.md §3.3): Quiz 30 + Mini layihə 30 + Final layihə 40, Diplom ≥ 70.

**SelfPaced (fərdi onlayn kurs):**
- Layihə təqdimatı **yoxdur** (mini layihə də, final layihə də).
- Əsas qiymətləndirmə meyarı yalnız **quizlərdir**: hər quiz üzrə ən yaxşı cəhd götürülür, keçid balı 60%-dir.
- Sertifikat şərti: bütün dərslər tamamlanıb **və** bütün quizlər keçilib.

**Nə etməli:**
1. UI-da SelfPaced kurslarda layihə/assignment bölmələri gizlənsin. API də SelfPaced kurs üçün layihə qiyməti qəbul etməsin.
2. `ICertificateEligibilityPolicy` və qiymət kitabçası SelfPaced kursda yalnız quiz göstəricisini göstərsin.
3. Testlər: hər iki kurs növü üçün qərar cədvəli.

### 7. [P1] Quizlərdə açıq suallar

1. `Question.Type` sahəsi olsun: `SingleChoice`, `MultipleChoice`, `OpenText`. Miqrasiya et.
2. `OpenText` sualı üçün nümunə cavab və ya rubrika saxlanılsın. Tələbə mətn cavabı yazsın.
3. Qiymətləndirmə belə olsun:
   - Açıq sualı olan cəhd `PendingReview` statusunda qalır.
   - **Müəllim** cavabı qiymətləndirir (bal + şərh).
   - **AI** nümunə cavab və rubrikaya əsasən bal təklif edir.
   - Seçim: Cohort kurslarında müəllim AI təklifini təsdiqləyir. SelfPaced kurslarda AI avtomatik qiymətləndirir. AI xəta verərsə, cəhd `PendingReview`-da qalır.
4. XP, növbəti dərsə keçid (gating) və sertifikat yalnız cəhd qiymətləndiriləndən sonra hesablanır.
5. Müəllim panelində «Yoxlanmalı cavablar» siyahısı olsun: pagination ilə və bildirişlə.
6. Quiz builder-də sual tipi seçilə bilsin.
7. Testlər: unit (bal hesabı, status) və inteqrasiya (submit → pending → grade → passed).

### 8. [P1] Canlı dərsi yoxlamaq üçün seed profillər

1. Seed-ə bu hesabları əlavə et (şifrə `Seed:DefaultPassword`-dən götürülsün, koda yazılmasın):
   - **müəllim:** `live.teacher@pragma.edu.az`;
   - **tələbə:** `live.student@pragma.edu.az`.
2. İkisi də eyni aktiv Cohort-a bağlı olsun. Bu Cohort-un **bu gün, indiki saata yaxın** planlanmış canlı dərsi (Jitsi LiveSession) olsun.
3. Seed idempotent olsun: təkrar işə salınanda dublikat yaratmasın.
4. README-də «Demo hesablar» bölməsini yenilə. Şifrəni yazma, yalnız haradan götürüldüyünü göstər.
5. Yoxlama addımları:
   - müəllim girib canlı dərsi başladır;
   - tələbə qrup səhifəsindən qoşulur;
   - davamiyyət yazılır.

### 9. Əvvəldən qalan açıq işlər

- Seed video linkləri (istifadəçi göndərəcək). Hər 2–3 dərsdən bir quiz qoyulsun, keçid balı 60%. Bu iş ayrıca branch-da aparılsın.
- Commit gözləyir:
  - Mərhələ 1–3: `feature/stage-1-registration-xp-avatar`.
  - Mərhələ 4: yeni branch `feature/stage-4-lms-audit`.
  - Hər ikisi istifadəçi təsdiqindən sonra.
- Açıq suallar:
  - Cohort üçün `MaxCapacity` (miqrasiya lazımdır).
  - AI kvotasının bazada saxlanması.
  - Ölü kodun silinməsi: `player.js`, `variants.html`.
  - P2 maddələri: Admin MVC-dəki emojilər, admin avatar düyməsinin mətni, liderlər cədvəlində şəkil üçün `@error` fallback.

---

## Tövsiyə olunan sıra

1 → 2 → 3 → 4 → 8 → 6 → 7 → 5 → 9

**Əsas səbəb:** demo üçün ən görünən xətalar əvvəl düzəlsin. Ən böyük iş olan açıq suallar (7) feature freeze-dən əvvəl bitsin.

Hər branch üçün: `feature/<mövzu>`, Conventional Commits. Commit və push yalnız təsdiqdən sonra.
