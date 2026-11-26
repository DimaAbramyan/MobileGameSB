using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Game.Infrastructure.Analytics;
using Unity.Services.Analytics;
using UnityEngine.UnityConsent;
// Editor-only test double. Never activates Unity Services or changes real consent.
public sealed class GameplayAnalyticsFake : Game.Infrastructure.Analytics.IAnalyticsService
{
    public readonly List<Event> Events = new();
    public bool ThrowOnSend, Reject;
    public AnalyticsInitializationState State => AnalyticsInitializationState.Ready;
    public bool IsInitialized => true;
    public bool CanRecordEvents => Consent == ConsentStatus.Granted;
    public string EnvironmentName => "test";
    public string LastError => null;
    public ConsentStatus Consent { get; private set; } = ConsentStatus.Granted;
    public event Action<AnalyticsInitializationState> StateChanged;
    public event Action<ConsentStatus> ConsentChanged;
    public Task<bool> InitializeAsync() => Task.FromResult(true);
    public Task<bool> RetryInitializationAsync() => InitializeAsync();
    public bool GrantConsent() { Consent = ConsentStatus.Granted; ConsentChanged?.Invoke(Consent); return true; }
    public bool RevokeConsent() { Consent = ConsentStatus.Denied; ConsentChanged?.Invoke(Consent); return true; }
    public bool TryRecordEvent(Event e)
    { if (ThrowOnSend) throw new InvalidOperationException("Test transport error"); if (Reject || !CanRecordEvents) return false; Events.Add(e); return true; }
    public bool TryRecordGameplayEvent(GameplayAnalyticsEvent e) => TryRecordEvent(e);
}

