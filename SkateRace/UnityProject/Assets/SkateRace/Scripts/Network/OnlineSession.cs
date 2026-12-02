using System;
using System.Threading.Tasks;
using UnityEngine;
#if SKATE_UGS
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
#endif

namespace SkateRace
{
    /// <summary>
    /// Online "quick race" through Unity Multiplayer Services (Relay under the hood), so two
    /// players anywhere in the world can find each other with no IP addresses or port forwarding.
    /// Joins any open race; if there is none, creates one and waits.
    /// One-time setup: Edit > Project Settings > Services, link this project to a Unity Cloud project.
    /// </summary>
    public static class OnlineSession
    {
        public static string LastError { get; private set; }

#if SKATE_UGS
        static ISession _session;

        public static async Task<bool> QuickRaceAsync()
        {
            LastError = null;
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync();
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                var quick = new QuickJoinOptions { Timeout = TimeSpan.FromSeconds(5), CreateSession = true };
                // Relay region: null = let Unity pick the best region automatically.
                var create = new SessionOptions { MaxPlayers = 2, Name = "SkateRace" }.WithRelayNetwork((string)null);
                // Starts Netcode as host (new race) or client (joined race) automatically.
                _session = await MultiplayerService.Instance.MatchmakeSessionAsync(quick, create);
                Debug.Log($"[Online] in session {_session.Id}, host: {_session.IsHost}");
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.LogError($"[Online] quick race failed: {e}");
                return false;
            }
        }

        public static async void Leave()
        {
            var s = _session;
            _session = null;
            if (s == null) return;
            try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning($"[Online] leave: {e.Message}"); }
        }
#else
        public static Task<bool> QuickRaceAsync()
        {
            LastError = "Multiplayer Services package not installed";
            return Task.FromResult(false);
        }
        public static void Leave() { }
#endif
    }
}
