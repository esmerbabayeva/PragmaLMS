# Pragma LMS — Təhvil Yoxlama Siyahısı (Checklist)

- [ ] `git status` təmizdir (izlənməyən müvəqqəti fayl və ya istənməyən dəyişiklik yoxdur)
- [ ] Bütün feature branch-lar yoxlanılıb və `main` branch-ına merge edilib
- [ ] `dotnet build` 0 xəta və 0 xəbərdarlıqla uğurla tamamlanır
- [ ] `dotnet test` bütün vahid və inteqrasiya testlərini yaşıl keçir
- [ ] `scripts/verify-secrets.ps1` skripti xətasız keçir
- [ ] `scripts/verify-frontend.ps1` skripti JS sintaksis və AZ/EN/RU i18n simmetriyasını təsdiqləyir
- [ ] `dotnet user-secrets` (`src/Pragma.API`) daxilində tələb olunan açarlar təyin olunub: `Jwt:SecretKey`, `Seed:AdminPassword`, `Seed:DefaultPassword`, `JaaS:AppId`, `JaaS:KeyId`, `JaaS:PrivateKey`, `Ai:GeminiApiKey` (istifadə olunursa)
- [ ] JaaS (8x8.vc) canlı dərs token generasiyası və qoşulma yoxlanılıb
- [ ] JaaS iki ayrı brauzerdə (müəllim + tələbə) real səs və görüntü ilə yoxlanılıb (headless testlər real medianı yoxlamır)
- [ ] İstifadə olunan digər açar adları (yalnız ad, dəyər yox) yoxlanılıb: `Google:ClientId`, `Smtp:Host`, `Smtp:Port`, `Smtp:User`, `Smtp:Password`, `Smtp:FromAddress`
- [ ] Bütün demo hesabları (`admin@`, `teacher@`, `instructor@`, `student@`, `leyla@`, `ali@pragma.edu.az`) ilə giriş işləyir
- [ ] Təmiz qovluqdan `git clone` -> `setup-dev.ps1` -> `dotnet ef database update` -> `dotnet run` sınağı keçirilib
- [ ] `README.md` aktual portlar, tələblər və işə salma təlimatları ilə yenilənib
- [ ] Repo xaricində tam ehtiyat nüsxə (`.zip` arxiv) yaradılıb
- [ ] Private key (`.pem`/`.key`) faylları və sirlər repozitoriyada deyil
- [ ] `.gitignore` yoxlanılıb (`appsettings.Development.json`, `appsettings.Local.json`, `secrets.json`, `.secrets/` istisna edilib)
- [ ] Təhvil forması və GitHub/layihə linki hazırlanıb və yoxlanılıb
