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
app.email = 'aytac@pragma.edu.az';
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

    [Fact]
    public void PortalSignInModal_AndRegisterPage_BothExposeGoogleSignIn_WithLocalizedLabels()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));
        var loginHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "login.html"));
        var registerHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "register.html"));

        // Portal Sign In modal
        Assert.Contains("https://accounts.google.com/gsi/client", portalHtml);
        Assert.Contains("src=\"js/google-signin.js\"", portalHtml);
        Assert.Contains("id=\"loginGoogleBtnContainer\"", portalHtml);
        Assert.Contains("x-text=\"t('login_or')\"", portalHtml);
        Assert.Contains("role=\"dialog\" aria-modal=\"true\" aria-labelledby=\"portalLoginTitle\"", portalHtml);
        Assert.Contains("initGoogleSignIn()", portalHtml);
        Assert.Contains("PragmaGoogleSignIn.mount('loginGoogleBtnContainer'", portalHtml);
        Assert.Contains("handleGoogleCredential", portalHtml);
        Assert.Contains("/api/v1/auth/google", portalHtml);

        // Standalone Login & Register pages also keep Google Sign-In
        Assert.Contains("id=\"googleBtnContainer\"", loginHtml);
        Assert.Contains("/api/v1/auth/google", loginHtml);
        Assert.Contains("id=\"googleBtnContainer\"", registerHtml);
        Assert.Contains("/api/v1/auth/google", registerHtml);

        // Multilingual keys exist in both index.html and external i18n bundles
        foreach (var key in new[] { "login_google_btn", "login_google_verifying", "login_or", "err_google_login" })
        {
            Assert.Contains($"\"{key}\":", portalHtml);
            foreach (var langFile in new[] { "az.js", "en.js", "ru.js" })
            {
                var langJs = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "js", "i18n", langFile));
                Assert.Contains($"{key}:", langJs);
            }
        }
    }

    [Fact]
    public void GoogleSignInScript_MountsButtonUpdatesLabelHidesWhenUnconfigured_AndReenablesOnErrors()
    {
        var root = FindRepoRoot();
        var scriptBody = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "js", "google-signin.js"));

        var testRunner = $@"
const assert = require('assert');

function createHarness(clientId, shouldThrowOnRequest = false) {{
    const parent = {{ style: {{ display: '' }} }};
    const span = {{ textContent: '' }};
    let clickHandler = null;
    const button = {{
        disabled: false,
        addEventListener(evt, fn) {{ if (evt === 'click') clickHandler = fn; }},
        querySelector(sel) {{ return sel === 'span' ? span : null; }}
    }};
    const container = {{
        parentElement: parent,
        _html: '',
        set innerHTML(v) {{ this._html = v; }},
        get innerHTML() {{ return this._html; }},
        querySelector(sel) {{ return sel === 'button' ? button : null; }}
    }};

    let tokenConfig = null;
    global.window = {{
        google: {{
            accounts: {{
                oauth2: {{
                    initTokenClient(cfg) {{
                        tokenConfig = cfg;
                        return {{
                            requestAccessToken() {{
                                if (shouldThrowOnRequest) throw new Error('popup_blocked');
                            }}
                        }};
                    }}
                }}
            }}
        }}
    }};
    global.google = global.window.google;
    global.document = {{
        getElementById(id) {{ return id === 'loginGoogleBtnContainer' ? container : null; }}
    }};
    global.fetch = async () => ({{
        ok: true,
        json: async () => ({{ googleClientId: clientId }})
    }});

    {scriptBody}

    return {{
        mount: global.window.PragmaGoogleSignIn.mount,
        parent,
        button,
        span,
        click: () => clickHandler(),
        getTokenConfig: () => tokenConfig
    }};
}}

(async () => {{
    // 1. Unconfigured clientId hides parent section (button + divider)
    const unconfigured = createHarness(null);
    const resNull = await unconfigured.mount('loginGoogleBtnContainer', {{ label: 'Continue with Google' }});
    assert.strictEqual(resNull, null);
    assert.strictEqual(unconfigured.parent.style.display, 'none');

    // 2. Configured clientId mounts, updates label, awaits onCredential and re-enables button
    const configured = createHarness('123456-abc.apps.googleusercontent.com');
    let receivedToken = null;
    let resolveCred;
    const handle = await configured.mount('loginGoogleBtnContainer', {{
        label: 'Google hesabı ilə daxil ol',
        onCredential: (payload) => new Promise((resolve) => {{
            receivedToken = payload.accessToken;
            resolveCred = resolve;
        }})
    }});
    assert.ok(handle);
    assert.strictEqual(configured.span.textContent, 'Google hesabı ilə daxil ol');
    handle.setLabel('Continue with Google');
    assert.strictEqual(configured.span.textContent, 'Continue with Google');

    configured.click();
    assert.strictEqual(configured.button.disabled, true);
    const callbackPromise = configured.getTokenConfig().callback({{ access_token: 'tok-xyz' }});
    assert.strictEqual(receivedToken, 'tok-xyz');
    assert.strictEqual(configured.button.disabled, true);
    resolveCred();
    await callbackPromise;
    assert.strictEqual(configured.button.disabled, false);

    // 3. Throwing requestAccessToken re-enables button and notifies onError
    const failing = createHarness('123456-abc.apps.googleusercontent.com', true);
    let errMsg = null;
    await failing.mount('loginGoogleBtnContainer', {{
        label: 'Continue with Google',
        onCredential: async () => {{}},
        onError: (e) => {{ errMsg = e; }}
    }});
    failing.click();
    assert.strictEqual(failing.button.disabled, false);
    assert.strictEqual(errMsg, 'popup_blocked');

    console.log('GOOGLE_SIGNIN_SCRIPT_OK');
}})().catch((e) => {{
    console.error(e);
    process.exit(1);
}});
";

        var stdout = RunNodeScript(testRunner);
        Assert.Contains("GOOGLE_SIGNIN_SCRIPT_OK", stdout);
    }

    [Fact]
    public void PortalConfirmDialog_ReplacesBrowserConfirmWithCenteredNativeDialog()
    {
        var root = FindRepoRoot();
        var portalHtml = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "index.html"));

        // Centered native <dialog> markup and scroll-containment CSS
        Assert.Contains("id=\"pragmaConfirmDialog\"", portalHtml);
        Assert.Contains("closedby=\"any\"", portalHtml);
        Assert.Contains("m-auto w-[calc(100%-2rem)] max-w-sm", portalHtml);
        Assert.Contains("<form method=\"dialog\"", portalHtml);
        Assert.Contains("value=\"cancel\" autofocus", portalHtml);
        Assert.Contains("dialog:modal { overscroll-behavior: contain; }", portalHtml);
        Assert.Contains("dialog::backdrop { overflow: hidden; overscroll-behavior: contain; }", portalHtml);
        Assert.Contains("confirmAction({", portalHtml);
        Assert.Contains("this.t('msg_confirm_cancel_pro')", portalHtml);

        // No bare browser confirm() calls remain outside the showModal capability fallback
        var bareConfirmCalls = Regex.Matches(portalHtml, @"(?<!\.)\bconfirm\s*\(").Count;
        Assert.Equal(0, bareConfirmCalls);

        // Multilingual keys exist in both index.html and external i18n bundles
        foreach (var key in new[] { "msg_confirm_cancel_pro", "confirm_cancel_pro_title", "confirm_cancel_pro_btn", "confirm_default_title", "confirm_btn_ok", "msg_confirm_delete_course" })
        {
            Assert.Contains($"\"{key}\":", portalHtml);
            foreach (var langFile in new[] { "az.js", "en.js", "ru.js" })
            {
                var langJs = File.ReadAllText(Path.Combine(root, "src", "Pragma.API", "wwwroot", "portal", "js", "i18n", langFile));
                Assert.Contains($"{key}:", langJs);
            }
        }

        // Execute real confirmAction + onConfirmDialogClose from index.html via Node.js
        var confirmMatch = Regex.Match(portalHtml, @"confirmAction\((?<p>[^)]*)\)\s*\{(?<body>[\s\S]*?\n\s*\},)");
        var closeMatch = Regex.Match(portalHtml, @"onConfirmDialogClose\((?<cp>[^)]*)\)\s*\{(?<cbody>[\s\S]*?\n\s*\},)");
        Assert.True(confirmMatch.Success, "confirmAction not found in index.html");
        Assert.True(closeMatch.Success, "onConfirmDialogClose not found in index.html");

        var confirmBody = confirmMatch.Groups["body"].Value.TrimEnd();
        if (confirmBody.EndsWith(",")) confirmBody = confirmBody[..^1];
        var closeBody = closeMatch.Groups["cbody"].Value.TrimEnd();
        if (closeBody.EndsWith(",")) closeBody = closeBody[..^1];

        var nodeScript = $@"
const assert = require('assert');
const dialog = {{
    open: false,
    returnValue: 'stale',
    showModal() {{ this.open = true; }}
}};
const ctx = {{
    confirmDialogState: {{ title: '', message: '', confirmText: '', cancelText: '', danger: true, _resolver: null }},
    $refs: {{ confirmDialog: dialog }},
    $nextTick: (fn) => Promise.resolve().then(fn),
    t: (k) => k,
    confirmAction({confirmMatch.Groups["p"].Value}) {{{confirmBody},
    onConfirmDialogClose({closeMatch.Groups["cp"].Value}) {{{closeBody}
}};

(async () => {{
    // 1. Confirm flow resets stale returnValue before open, resolves true on 'confirm', resets returnValue
    const p1 = ctx.confirmAction({{ title: 'T', message: 'M', confirmText: 'Yes' }});
    await Promise.resolve();
    assert.strictEqual(dialog.open, true);
    assert.strictEqual(dialog.returnValue, '');
    dialog.open = false;
    dialog.returnValue = 'confirm';
    ctx.onConfirmDialogClose();
    assert.strictEqual(await p1, true);
    assert.strictEqual(dialog.returnValue, '');

    // 2. Cancel / Esc flow resolves false
    const p2 = ctx.confirmAction({{ message: 'Cancel test' }});
    await Promise.resolve();
    dialog.open = false;
    dialog.returnValue = '';
    ctx.onConfirmDialogClose();
    assert.strictEqual(await p2, false);

    console.log('CONFIRM_DIALOG_OK');
}})().catch(e => {{ console.error(e); process.exit(1); }});
";
        var stdout = RunNodeScript(nodeScript);
        Assert.Contains("CONFIRM_DIALOG_OK", stdout);
    }
}
