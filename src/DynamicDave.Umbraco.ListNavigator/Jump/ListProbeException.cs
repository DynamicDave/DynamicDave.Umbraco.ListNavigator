namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>Umbraco's list view service refused a read; <see cref="Status"/> is the name of its operation status.</summary>
public sealed class ListProbeException(string status) : Exception($"The list view service returned {status}.")
{
    public string Status { get; } = status;
}
