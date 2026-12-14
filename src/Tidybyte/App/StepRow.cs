using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Rules;

namespace Tidybyte.App;

public enum StepState { Pending, Scanning, Done, Skipped }

public sealed class StepRow : Observable
{
    public string RuleId { get; }
    public string Title { get; }
    public string? Description { get; }
    public bool RequiresAdmin { get; }

    private double _share;
    /// <summary>This step's bytes relative to the biggest step so far (0..1), for the bar.</summary>
    public double Share { get => _share; set => Set(ref _share, value); }

    private StepState _state;
    public StepState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            Raise(nameof(IsPending));
            Raise(nameof(IsScanning));
            Raise(nameof(IsDone));
            Raise(nameof(IsSkipped));
            Raise(nameof(StateMarker));
            Raise(nameof(SizeText));
        }
    }

    private long _bytes;
    public long Bytes
    {
        get => _bytes;
        set { if (Set(ref _bytes, value)) Raise(nameof(SizeText)); }
    }

    public bool IsPending => State == StepState.Pending;
    public bool IsScanning => State == StepState.Scanning;
    public bool IsDone => State == StepState.Done;
    public bool IsSkipped => State == StepState.Skipped;

    public string StateMarker => State switch
    {
        StepState.Scanning => "",
        StepState.Done => "",
        StepState.Skipped => "–",
        _ => ""
    };

    public string SizeText => State switch
    {
        StepState.Done when Bytes > 0 => Sizing.Humanize(Bytes),
        StepState.Done => "nothing",
        StepState.Skipped => "needs admin",
        StepState.Scanning => "checking",
        _ => ""
    };

    public StepRow(Rule r)
    {
        RuleId = r.Id;
        Title = r.Title;
        Description = r.Description;
        RequiresAdmin = r.RequiresAdmin;
        _state = StepState.Pending;
    }
}
