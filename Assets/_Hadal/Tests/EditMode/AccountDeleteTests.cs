using System;
using System.Threading.Tasks;
using HADAL.Shared.Auth;
using Hadal.Core.Network;
using Hadal.UI;
using NUnit.Framework;
using UnityEngine;

namespace Hadal.Tests.EditMode
{
    /// <summary>Store policy: a player deletes their own account from Settings → Support, with a two-tap confirmation.</summary>
    public sealed class AccountDeleteTests
    {
        private GameObject _root;
        private FakeAccount _account;
        private AccountPanelView _panel;
        private string _language;
        private Action _restart;
        private int _delay;
        private int _restarts;

        [SetUp]
        public void SetUp()
        {
            _language = Loc.Current;
            Loc.Use("tr");
            _restart = SessionRestart.Handler;
            SessionRestart.Handler = () => _restarts++;
            _delay = AccountPanelView.DeleteRestartDelayMs;
            AccountPanelView.DeleteRestartDelayMs = 0;
            _root = new GameObject("AccountDeleteTests");
            _account = new FakeAccount();
            _panel = AccountPanelView.Create(_root.transform, _account);
            _panel.OpenDelete();
        }

        [TearDown]
        public void TearDown()
        {
            SessionRestart.Handler = _restart;
            AccountPanelView.DeleteRestartDelayMs = _delay;
            Loc.Use(_language);
            UnityEngine.Object.DestroyImmediate(_root);
        }

        [Test]
        public void The_first_tap_only_arms_the_button()
        {
            Press();

            Assert.AreEqual(0, _account.Deletes);
            Assert.AreEqual(Loc.T("delete.confirm"), _panel.DeleteButtonText);
        }

        [Test]
        public void The_second_tap_deletes_and_restarts_as_a_new_guest()
        {
            _account.Next = new AccountResult<DeleteAccountResponse>(new DeleteAccountResponse { deleted = true }, null);
            Press();
            Press();

            Assert.AreEqual(1, _account.Deletes);
            Assert.AreEqual("Hesabın silindi.", _panel.DeleteMessage);
            Assert.AreEqual(1, _restarts);
        }

        [Test]
        public void A_failure_says_why_and_disarms_the_button()
        {
            _account.Next = new AccountResult<DeleteAccountResponse>(null, AccountResult<DeleteAccountResponse>.NetworkError);
            Press();
            Press();

            Assert.AreEqual(Loc.Error(AccountResult<DeleteAccountResponse>.NetworkError), _panel.DeleteMessage);
            Assert.AreEqual(Loc.T("delete.button"), _panel.DeleteButtonText);
            Assert.AreEqual(0, _restarts);
        }

        // The fake answers synchronously, so each tap runs to the end inside this call.
        private void Press()
        {
            var task = _panel.PressDeleteAsync();
            Assert.IsTrue(task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private sealed class FakeAccount : IAccountService
        {
            public AccountResult<DeleteAccountResponse> Next;
            public int Deletes;

            public ProfileResponse Profile => null;
            public bool IsProtected => false;
            public event Action<ProfileResponse> ProfileChanged { add { } remove { } }

            public Task<AccountResult<DeleteAccountResponse>> DeleteAccountAsync()
            {
                Deletes++;
                return Task.FromResult(Next);
            }

            public Task<AccountResult<ProfileResponse>> RefreshProfileAsync() =>
                Task.FromResult(new AccountResult<ProfileResponse>(null, "Offline"));

            public Task<AccountResult<ProfileResponse>> SetDisplayNameAsync(string displayName) => throw new NotSupportedException();
            public Task<AccountResult<TransferCodeResponse>> CreateTransferCodeAsync(string password) => throw new NotSupportedException();
            public Task<AccountResult<AuthResponse>> SignInWithTransferAsync(string transferCode, string password) => throw new NotSupportedException();
            public Task<AccountResult<CouponRedeemResponse>> RedeemCouponAsync(string code) => throw new NotSupportedException();
            public bool CanUseGoogle => false;
            public bool IsGoogleLinked => false;
            public string GoogleEmail => string.Empty;
            public Task<AccountResult<ProfileResponse>> LinkGoogleAsync() => throw new NotSupportedException();
            public Task<AccountResult<AuthResponse>> SignInWithGoogleAsync() => throw new NotSupportedException();
        }
    }
}
