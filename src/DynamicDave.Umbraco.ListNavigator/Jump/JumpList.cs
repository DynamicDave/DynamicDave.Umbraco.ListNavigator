using Umbraco.Cms.Core;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>A sort field the jump bar can jump in.</summary>
public enum JumpField
{
    Name,
    CreateDate,
    UpdateDate,
}

/// <summary>
/// The list a jump runs in: the children of <see cref="ParentId"/> of one object type (document or media), in the
/// order and with the filter of the list view the editor sees. <see cref="Field"/> is null for an order the list
/// view accepts but the jump bar does not jump in (sort order, a custom property).
/// </summary>
public sealed record JumpList(Guid ObjectType, int ParentId, JumpField? Field, Direction Direction, string? Culture, string? Filter);

/// <summary>One child of the list: its node id and the value it is sorted on.</summary>
public sealed record JumpListRow(int Id, string? Name, DateTime? Date);

/// <summary>Either the list to jump in or the name of the status Umbraco's list view service would refuse the request with.</summary>
public sealed record JumpListResolution(JumpList? List, string? Error);
