namespace DynamicDave.Umbraco.ListNavigator;

/// <summary>Settings from the <c>DynamicDave:ListNavigator</c> configuration section: which kinds of list get the navigator.</summary>
public class ListNavigatorOptions
{
    /// <summary>Content (document) lists.</summary>
    public bool Content { get; set; } = true;

    /// <summary>Media lists.</summary>
    public bool Media { get; set; } = true;

    /// <summary>Member lists.</summary>
    public bool Members { get; set; } = true;

    /// <summary>User lists.</summary>
    public bool Users { get; set; } = true;

    /// <summary>Every other collection list.</summary>
    public bool Other { get; set; } = true;
}
