using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Pragma.UnitTests;

public class Stage12RegisterAndProfileUnitTests
{
    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            if (File.Exists(Path.Combine(current.FullName, "PragmaLMS.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Repository root (PragmaLMS.slnx) not found.");
    }

    private static string RunNodeScript(string script)
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"pragma-test-{Guid.NewGuid():N}.cjs");
        File.WriteAllText(tempFile, script, new UTF8Encoding(false));
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "node",
                Arguments = $"\"{tempFile}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(10000);
            Assert.True(proc.ExitCode == 0, $"Node script failed (exit {proc.ExitCode}): {stderr}\n{stdout}");
            return stdout;
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void RegisterPage_HasRequiredFields_GoogleSignIn_LoginLink_AndNoAlertOrXHtml()
    {
        var root = FindRepoRoot();
        var registerHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "register.html"));

        Assert.Contains("id=\"regFirstName\"", registerHtml);
        Assert.Contains("id=\"regLastName\"", registerHtml);
        Assert.Contains("id=\"regEmail\"", registerHtml);
        Assert.Contains("id=\"regPassword\"", registerHtml);
        Assert.Contains("id=\"regConfirmPassword\"", registerHtml);
        Assert.Contains("autocomplete=\"given-name\"", registerHtml);
        Assert.Contains("autocomplete=\"family-name\"", registerHtml);
        Assert.Contains("autocomplete=\"new-password\"", registerHtml);
        Assert.Contains("id=\"googleBtnContainer\"", registerHtml);
        Assert.Contains("/api/v1/auth/google", registerHtml);
        Assert.Contains("/api/v1/auth/register", registerHtml);
        Assert.Contains("href=\"/portal/login.html\"", registerHtml);
        Assert.DoesNotContain("alert(", registerHtml);
        Assert.DoesNotContain("x-html", registerHtml);
    }

    [Fact]
    public void LoginAndPortal_LinkToRegisterPage_WithoutDuplicateRegisterForm()
    {
        var root = FindRepoRoot();
        var loginHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "login.html"));
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));
        var programCs = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "Program.cs"));

        Assert.Contains("href=\"/portal/register.html\"", loginHtml);
        Assert.Contains("href=\"/portal/register.html\"", portalHtml);
        Assert.DoesNotContain("/api/v1/auth/register", loginHtml);
        Assert.DoesNotContain("/api/v1/auth/register", portalHtml);
        Assert.Contains("MapGet(\"/register\"", programCs);
    }

    [Fact]
    public void RegisterApp_Script_ValidatesFieldsPasswordPolicyAndServerErrors()
    {
        var root = FindRepoRoot();
        var registerHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "register.html"));
        var match = Regex.Match(registerHtml, @"<script>\s*(function registerApp\(\)[\s\S]*?)\s*</script>");
        Assert.True(match.Success, "Could not locate registerApp script block.");

        var scriptBody = match.Groups[1].Value;
        var testRunner = $@"
const assert = require('assert');
global.localStorage = {{ _d: {{}}, getItem(k) {{ return this._d[k] ?? null; }}, setItem(k, v) {{ this._d[k] = String(v); }} }};
global.document = {{ documentElement: {{ lang: 'az', classList: {{ add() {{}}, remove() {{}} }} }}, title: '' }};
global.window = {{ matchMedia: () => ({{ matches: true }}) }};
{scriptBody}

const app = registerApp();
app.setLang('en');
assert.strictEqual(app.validateAll(), false);
assert.ok(app.errors.firstName.length > 0);
assert.ok(app.errors.lastName.length > 0);
assert.ok(app.errors.email.length > 0);
assert.ok(app.errors.password.length > 0);

app.firstName = 'Test';
app.lastName = 'User';
app.email = 'student@pragma.edu.az';
app.password = 'weak';
app.confirmPassword = 'weak';
assert.strictEqual(app.validateAll(), false);
assert.strictEqual(app.errors.password, app.t('err_pw_weak'));

app.password = 'Str0ng!Pass#1';
app.confirmPassword = 'Mismatch!1';
assert.strictEqual(app.validateAll(), false);
assert.strictEqual(app.errors.confirmPassword, app.t('err_pw_mismatch'));

app.confirmPassword = 'Str0ng!Pass#1';
assert.strictEqual(app.validateAll(), true);

app.setLang('ru');
const dupMsg = app.extractServerError({{ title: 'Auth.EmailExists' }});
assert.strictEqual(dupMsg, app.t('err_email_exists'));
console.log('REGISTER_APP_OK');
";

        var stdout = RunNodeScript(testRunner);
        Assert.Contains("REGISTER_APP_OK", stdout);
    }

    [Fact]
    public void OwnProfileView_ExistsInPortal_WithHeroStudentAndStaffSections_AndNoAlertOrXHtml()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));

        Assert.Contains("openMyProfile()", portalHtml);
        Assert.Contains("x-show=\"activeView === 'profile' && token\"", portalHtml);
        Assert.Contains("t('nav_my_profile')", portalHtml);
        Assert.Contains("openAccountSettings('profile')", portalHtml);
        Assert.Contains("userCreatedAtUtc", portalHtml);
        Assert.Contains("profileForm.bio || t('profile_no_bio')", portalHtml);
        Assert.Contains("t('profile_private_hint')", portalHtml);
        Assert.Contains("profileCompletedCourses", portalHtml);
        Assert.Contains("profileInProgressCourses", portalHtml);
        Assert.Contains("profileCohortCertificates", portalHtml);
        Assert.Contains("t('profile_teaching_title')", portalHtml);
        Assert.Contains("'#profile': 'profile'", portalHtml);
        Assert.DoesNotContain("alert(", portalHtml);
        Assert.DoesNotContain("x-html", portalHtml);
    }

    [Fact]
    public void PasswordFields_AcrossPortalAndAdmin_HaveAccessibleEyeToggleButtons()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));
        var loginHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "login.html"));
        var registerHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "register.html"));
        var adminLoginHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.Admin", "Views", "Account", "Login.cshtml"));
        var adminProfileHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.Admin", "Views", "Profile", "Index.cshtml"));

        // Portal giriş modalı (#portalLoginPassword)
        Assert.Contains("id=\"portalLoginPassword\"", portalHtml);
        Assert.Contains("showLoginPw ? 'text' : 'password'", portalHtml);
        Assert.Contains(":aria-label=\"showLoginPw ? t('btn_hide_password') : t('btn_show_password')\"", portalHtml);
        Assert.Contains(":aria-pressed=\"showLoginPw ? 'true' : 'false'\"", portalHtml);

        // Portal Ayarlar > Təhlükəsizlik & E-poçt dəyişmə şifrə sahələri
        foreach (var varName in new[] { "showEmailPw", "showCurrentPw", "showNewPw", "showConfirmPw" })
        {
            Assert.Contains($":aria-label=\"{varName} ? t('btn_hide_password') : t('btn_show_password')\"", portalHtml);
            Assert.Contains($":aria-pressed=\"{varName} ? 'true' : 'false'\"", portalHtml);
        }

        // Portal login.html
        Assert.Contains("id=\"loginPasswordValue\"", loginHtml);
        Assert.Contains("autocomplete=\"current-password\"", loginHtml);
        Assert.Contains(":aria-label=\"revealPassword ? pwToggleLabel(true) : pwToggleLabel(false)\"", loginHtml);
        Assert.Contains(":aria-pressed=\"revealPassword ? 'true' : 'false'\"", loginHtml);

        // Portal register.html (şifrə və təkrar sahələri, hər biri ayrıca düymə)
        Assert.Contains(":aria-pressed=\"showPassword ? 'true' : 'false'\"", registerHtml);
        Assert.Contains(":aria-label=\"showPassword ? t('hide_pw') : t('show_pw')\"", registerHtml);
        Assert.Contains(":aria-pressed=\"showConfirmPassword ? 'true' : 'false'\"", registerHtml);
        Assert.Contains(":aria-label=\"showConfirmPassword ? t('hide_pw') : t('show_pw')\"", registerHtml);

        // Admin MVC Login & Profile
        Assert.Contains("id=\"toggleAdminLoginPassword\"", adminLoginHtml);
        Assert.Contains("type=\"button\"", adminLoginHtml);
        Assert.Contains("padding-right: 2.5rem", adminLoginHtml);
        Assert.Contains("autocomplete=\"current-password\"", adminLoginHtml);
        Assert.Contains("aria-label=\"Şifrəni göstər\"", adminLoginHtml);
        Assert.Contains("aria-pressed=\"false\"", adminLoginHtml);
        Assert.Contains("fa-eye-slash", adminLoginHtml);

        Assert.Contains("aria-label=\"Şifrəni göstər\"", adminProfileHtml);
        Assert.Contains("btn.setAttribute('aria-pressed'", adminProfileHtml);
    }
}
