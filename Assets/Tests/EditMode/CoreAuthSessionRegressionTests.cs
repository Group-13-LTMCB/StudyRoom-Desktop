using System;
using System.Net.Http;
using System.Reflection;
using CozyFocus.Core;
using NUnit.Framework;
using GotrueFailureHint = Supabase.Gotrue.Exceptions.FailureHint;
using Supabase.Gotrue.Exceptions;
using Supabase.Postgrest.Exceptions;
using UnityEngine;

namespace CozyFocus.Tests.EditMode
{
    public class CoreAuthSessionRegressionTests
    {
        private readonly System.Collections.Generic.List<GameObject> _createdObjects =
            new System.Collections.Generic.List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();

            SetAutoProperty(typeof(FocusSessionManager), null, "Instance", null);
            SetAutoProperty(typeof(SupabaseManager), null, "Instance", null);

            AuthService.ClearSavedSessionStatic();
        }

        // ── S1-09: FocusSessionManager.IsRetryable ─────────────────────────────

        [TestCase(0, true)]
        [TestCase(401, true)]
        [TestCase(408, true)]
        [TestCase(429, true)]
        [TestCase(500, true)]
        [TestCase(503, true)]
        [TestCase(400, false)]
        [TestCase(403, false)]
        [TestCase(404, false)]
        [TestCase(409, false)]
        [TestCase(422, false)]
        public void IsRetryableStatusCode_ClassifiesTransientAndAuthExpiryAsRetryable(int statusCode, bool expected)
        {
            Assert.AreEqual(expected, FocusSessionManager.IsRetryableStatusCode(statusCode));
        }

        [TestCase(0, true)]
        [TestCase(401, true)]
        [TestCase(408, true)]
        [TestCase(429, true)]
        [TestCase(502, true)]
        [TestCase(400, false)]
        [TestCase(404, false)]
        public void IsRetryable_PostgrestException_MatchesStatusPolicy(int statusCode, bool expected)
        {
            var ex = CreatePostgrestException(statusCode, "test error");
            Assert.AreEqual(expected, FocusSessionManager.IsRetryable(ex));
        }

        [Test]
        public void IsRetryable_NonPostgrestException_IsRetryable()
        {
            Assert.IsTrue(FocusSessionManager.IsRetryable(new HttpRequestException("offline")));
            Assert.IsTrue(FocusSessionManager.IsRetryable(new TimeoutException("timed out")));
        }

        // ── S4B-10: FocusSessionManager.CurrentSessionTag lifecycle ────────────

        [Test]
        public void CurrentSessionTag_DefaultsToStudy_NormalizesAndResetsOnCancel()
        {
            var go = new GameObject("FocusSessionManager_Test");
            _createdObjects.Add(go);
            var mgr = go.AddComponent<FocusSessionManager>();

            Assert.AreEqual("Study", mgr.CurrentSessionTag);

            mgr.SetSessionTag("  Code  ");
            Assert.AreEqual("Code", mgr.CurrentSessionTag);

            mgr.SetSessionTag("   ");
            Assert.AreEqual("Study", mgr.CurrentSessionTag);

            mgr.SetSessionTag("Exam");
            Assert.AreEqual("Exam", mgr.CurrentSessionTag);

            SetAutoProperty(typeof(FocusSessionManager), mgr, "IsSessionActive", true);
            mgr.CancelLocalSession();
            Assert.IsFalse(mgr.IsSessionActive);
            Assert.AreEqual("Study", mgr.CurrentSessionTag);
        }

        // ── S1-10: Duplicate FocusSessionManager destroys component only ────────

        [Test]
        public void Awake_DuplicateComponent_DestroysComponentWithoutDestroyingSharedGameObject()
        {
            var primaryGo = new GameObject("FocusSessionManager_Primary");
            _createdObjects.Add(primaryGo);
            var primary = primaryGo.AddComponent<FocusSessionManager>();
            InvokePrivateMethod(primary, "Awake");
            Assert.AreSame(primary, FocusSessionManager.Instance);

            var sharedServicesGo = new GameObject("[Services]_Test");
            _createdObjects.Add(sharedServicesGo);
            var siblingSupabase = sharedServicesGo.AddComponent<SupabaseManager>();
            var duplicate = sharedServicesGo.AddComponent<FocusSessionManager>();

            InvokePrivateMethod(duplicate, "Awake");

            Assert.IsTrue(sharedServicesGo != null, "Shared GameObject must not be destroyed by duplicate FocusSessionManager.");
            Assert.IsTrue(siblingSupabase != null, "Sibling SupabaseManager on shared GameObject must remain intact.");
            Assert.IsTrue(duplicate == null, "Duplicate FocusSessionManager component should be destroyed.");
            Assert.AreSame(primary, FocusSessionManager.Instance);
        }

        // ── S1-01: FocusSessionService.GetRegisteredClient requires IsInitialized

        [Test]
        public void GetRegisteredClient_ReturnsNullUntilSupabaseManagerIsInitialized()
        {
            Assert.IsNull(FocusSessionService.GetRegisteredClient());

            var go = new GameObject("SupabaseManager_Test");
            _createdObjects.Add(go);
            var manager = go.AddComponent<SupabaseManager>();
            SetAutoProperty(typeof(SupabaseManager), null, "Instance", manager);

            var dummyClient = new Supabase.Client(
                "https://example.invalid",
                "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.e30.sig");
            SetAutoProperty(typeof(SupabaseManager), manager, "Client", dummyClient);
            SetAutoProperty(typeof(SupabaseManager), manager, "IsInitialized", false);

            Assert.IsNull(FocusSessionService.GetRegisteredClient());

            SetAutoProperty(typeof(SupabaseManager), manager, "IsInitialized", true);
            Assert.AreSame(dummyClient, FocusSessionService.GetRegisteredClient());
        }

        // ── S1-04 & S1-05: AuthService error classification & session clearing ─

        [Test]
        public void ClearSavedSessionStatic_RemovesTokensEmailAndDisplayName()
        {
            PlayerPrefs.SetInt("VNUFocus_RememberMe", 1);
            PlayerPrefs.SetString("VNUFocus_AccessToken", "acc.tok.en");
            PlayerPrefs.SetString("VNUFocus_RefreshToken", "ref_tok");
            PlayerPrefs.SetString(AuthService.PrefKeySavedEmail, "sv@vnu.edu.vn");
            PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, "sv");
            PlayerPrefs.Save();

            Assert.IsTrue(AuthService.HasSavedSession());

            AuthService.ClearSavedSessionStatic();

            Assert.IsFalse(AuthService.HasSavedSession());
            Assert.IsFalse(PlayerPrefs.HasKey("VNUFocus_RememberMe"));
            Assert.IsFalse(PlayerPrefs.HasKey("VNUFocus_AccessToken"));
            Assert.IsFalse(PlayerPrefs.HasKey("VNUFocus_RefreshToken"));
            Assert.IsFalse(PlayerPrefs.HasKey(AuthService.PrefKeySavedEmail));
            Assert.IsFalse(PlayerPrefs.HasKey(AuthService.PrefKeyDisplayName));
            Assert.AreEqual(string.Empty, AuthService.GetSavedSessionEmail());
        }

        [Test]
        public void ShouldClearSessionOnRestoreError_DistinguishesAuthRejectionFromTransientErrors()
        {
            Assert.IsFalse(AuthService.ShouldClearSessionOnRestoreError(new HttpRequestException("dns failed")));
            Assert.IsFalse(AuthService.ShouldClearSessionOnRestoreError(new TimeoutException("timeout")));
            Assert.IsFalse(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(0, GotrueFailureHint.Reason.Offline, "")));
            Assert.IsFalse(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(503, GotrueFailureHint.Reason.Unknown, "{\"error\":\"unavailable\"}")));
            Assert.IsFalse(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(429, GotrueFailureHint.Reason.UserTooManyRequests, "rate limit")));

            Assert.IsTrue(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(400, GotrueFailureHint.Reason.Unknown, "{\"error\":\"invalid_grant\"}")));
            Assert.IsTrue(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(401, GotrueFailureHint.Reason.Unknown, "unauthorized")));
            Assert.IsTrue(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(403, GotrueFailureHint.Reason.Unknown, "forbidden")));
            Assert.IsTrue(AuthService.ShouldClearSessionOnRestoreError(
                CreateGotrueException(0, GotrueFailureHint.Reason.InvalidRefreshToken, "bad token")));
        }

        [TestCase("a.b.c", true)]
        [TestCase("header.payload.sig", true)]
        [TestCase("", false)]
        [TestCase(null, false)]
        [TestCase("not-a-jwt", false)]
        [TestCase("a.b.", false)]
        public void IsCompactJwt_ValidatesThreeNonEmptySegments(string token, bool expected)
        {
            Assert.AreEqual(expected, AuthService.IsCompactJwt(token));
        }

        // ── StudentDisplayNameService validation & fallback ────────────────────

        [Test]
        public void StudentDisplayNameService_ValidatesLengthWhitespaceAndRejectsDefaultPlaceholders()
        {
            Assert.IsTrue(StudentDisplayNameService.TryValidateDisplayName("  Minh   Khoa  ", out string normalized, out string err));
            Assert.AreEqual("Minh Khoa", normalized);
            Assert.AreEqual(string.Empty, err);

            Assert.IsTrue(StudentDisplayNameService.TryValidateDisplayName("@Noer", out string strippedAt, out _));
            Assert.AreEqual("Noer", strippedAt);

            Assert.IsFalse(StudentDisplayNameService.TryValidateDisplayName("An", out _, out _), "Under 3 chars must fail.");
            Assert.IsFalse(StudentDisplayNameService.TryValidateDisplayName("1234567890123456789", out _, out _), "Over 18 chars must fail.");
            Assert.IsFalse(StudentDisplayNameService.TryValidateDisplayName("Sinh viên VNU", out _, out _), "Default DB placeholder must fail.");
            Assert.IsFalse(StudentDisplayNameService.TryValidateDisplayName("<script>", out _, out _), "Angle brackets must fail.");
        }

        [Test]
        public void StudentDisplayNameService_IgnoresDefaultPlaceholderInPrefs_AndFallsBackToEmailPrefix()
        {
            StudentDisplayNameService.ClearCache();
            PlayerPrefs.SetInt("VNUFocus_RememberMe", 1);
            PlayerPrefs.SetString("VNUFocus_RefreshToken", "rt_dummy");
            PlayerPrefs.SetString(AuthService.PrefKeySavedEmail, "25520722@gm.uit.edu.vn");
            PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, "Sinh viên VNU");

            Assert.AreEqual("25520722", StudentDisplayNameService.ResolveCurrentDisplayName("Khách"));

            string notified = null;
            StudentDisplayNameService.OnDisplayNameChanged += name => notified = name;
            StudentDisplayNameService.SetLocalCachedDisplayName("Minh Khoa");

            Assert.AreEqual("Minh Khoa", notified);
            Assert.AreEqual("Minh Khoa", StudentDisplayNameService.ResolveCurrentDisplayName("Khách"));
        }

        [Test]
        public void StudentDisplayNameService_PrefersRenamedLocalNameForSameUser_OverStaleUserMetadata_WithoutLeakingToOtherUsers()
        {
            try
            {
                StudentDisplayNameService.ClearCache();
                StudentDisplayNameService.SetLocalCachedDisplayName("Noer Renamed", "user-A");
                // Clear RAM cache to simulate restarting the app before server sync completes
                StudentDisplayNameService.ClearCache();

                var staleMetadata = new System.Collections.Generic.Dictionary<string, object>
                {
                    { "student_name", "Old Signup Name" }
                };

                Assert.AreEqual(
                    "Noer Renamed",
                    StudentDisplayNameService.ResolveDisplayNameForUser("user-A", staleMetadata, "Khách"),
                    "Same user must keep renamed local name over stale user_metadata.");

                Assert.AreEqual(
                    "Old Signup Name",
                    StudentDisplayNameService.ResolveDisplayNameForUser("user-B", staleMetadata, "Khách"),
                    "Renamed local name belonging to user-A must not leak onto user-B.");
            }
            finally
            {
                PlayerPrefs.DeleteKey(StudentDisplayNameService.PrefKeyDisplayNameUid);
                StudentDisplayNameService.ClearCache();
            }
        }

        [TestCase("sv@vnu.edu.vn", true)]
        [TestCase("25520722@gm.uit.edu.vn", true)]
        [TestCase("", false)]
        [TestCase("not-an-email", false)]
        [TestCase("a@b", false)]
        [TestCase("@vnu.edu.vn", false)]
        [TestCase("a@b.", false)]
        public void LoginUIController_IsValidEmailFormat_ValidatesCommonCases(string email, bool expected)
        {
            Assert.AreEqual(expected, LoginUIController.IsValidEmailFormat(email));
        }

        [Test]
        public void AuthErrorFormatter_MapsKnownSupabaseErrorsToVietnamese()
        {
            Assert.AreEqual("Không thể kết nối máy chủ xác thực.", AuthErrorFormatter.Format(null));
            Assert.AreEqual("Không thể kết nối máy chủ xác thực.", AuthErrorFormatter.Format(string.Empty));
            Assert.AreEqual("Email hoặc mật khẩu không chính xác.", AuthErrorFormatter.Format("Invalid login credentials"));
            Assert.AreEqual("Email chưa được xác nhận. Vui lòng kiểm tra mã OTP.", AuthErrorFormatter.Format("Email not confirmed"));
            Assert.AreEqual("Email này đã được đăng ký trước đó. Hãy chuyển sang Đăng nhập.", AuthErrorFormatter.Format("User already registered"));
            Assert.AreEqual("Mã OTP không đúng hoặc đã hết hạn.", AuthErrorFormatter.Format("Token has expired or is invalid"));
            Assert.AreEqual("Bạn thao tác quá nhanh. Vui lòng đợi 60 giây rồi thử lại.", AuthErrorFormatter.Format("email rate limit exceeded"));
            Assert.AreEqual("Lỗi: Unexpected 502", AuthErrorFormatter.Format("Unexpected 502"));
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static PostgrestException CreatePostgrestException(int statusCode, string message)
        {
            var ex = new PostgrestException(message);
            SetAutoProperty(typeof(PostgrestException), ex, "StatusCode", statusCode);
            return ex;
        }

        private static GotrueException CreateGotrueException(int statusCode, GotrueFailureHint.Reason reason, string content)
        {
            var ex = new GotrueException(content, reason);
            SetAutoProperty(typeof(GotrueException), ex, "StatusCode", statusCode);
            SetAutoProperty(typeof(GotrueException), ex, "Content", content);
            return ex;
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method, $"Expected private method {methodName} on {target.GetType().Name}.");
            method.Invoke(target, null);
        }

        private static void SetAutoProperty(Type type, object target, string propertyName, object value)
        {
            var prop = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (prop != null && prop.SetMethod != null)
            {
                prop.SetValue(target, value);
                return;
            }

            var field = type.GetField($"<{propertyName}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            Assert.NotNull(field, $"Could not find property setter or backing field for {type.Name}.{propertyName}.");
            field.SetValue(target, value);
        }
    }
}
