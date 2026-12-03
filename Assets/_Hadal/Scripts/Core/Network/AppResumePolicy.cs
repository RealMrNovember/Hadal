namespace Hadal.Core.Network
{
    /// <summary>What the client does when the app comes back to the foreground.</summary>
    public enum ResumeAction
    {
        /// <summary>A short trip away (notification shade, a sign-in sheet): the socket is trusted as it is.</summary>
        None,

        /// <summary>Long enough for the OS or the tunnel to have dropped the socket half-open: reconnect for a fresh snapshot.</summary>
        Reconnect,

        /// <summary>Long enough for a release or maintenance to have happened: check the manifest again, then reconnect.</summary>
        RecheckAndReconnect
    }

    /// <summary>
    /// Background/foreground rule (ROADMAP §1, mobile). Android keeps a backgrounded socket "Open" long after the network
    /// let it go, so nothing would arrive and the client would sit on stale state; a fresh handshake brings the
    /// authoritative snapshot (timers that finished while away, attacks, mail) and a fresh access token.
    /// </summary>
    public static class AppResumePolicy
    {
        /// <summary>Away at least this long: reconnect. Under the gateway's 20 s keep-alive the socket is still alive.</summary>
        public const double ReconnectAfterSeconds = 20;

        /// <summary>Away at least this long: the update/maintenance check runs again as if the app had just started.</summary>
        public const double RecheckAfterSeconds = 30 * 60;

        public static ResumeAction Decide(double awaySeconds)
        {
            if (awaySeconds >= RecheckAfterSeconds)
                return ResumeAction.RecheckAndReconnect;
            return awaySeconds >= ReconnectAfterSeconds ? ResumeAction.Reconnect : ResumeAction.None;
        }
    }
}
