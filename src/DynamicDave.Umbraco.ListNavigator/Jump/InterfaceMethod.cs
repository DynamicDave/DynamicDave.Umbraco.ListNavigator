using System.Reflection;

namespace DynamicDave.Umbraco.ListNavigator.Jump;

/// <summary>
/// Calls an interface method that Umbraco 18 moved to a base interface (for example
/// <c>IContentService.GetById(Guid)</c> became <c>IContentServiceBase&lt;IContent&gt;.GetById(Guid)</c>).
/// A direct call compiled against 17 is bound to the declaring interface and throws MissingMethodException on 18;
/// this looks the method up on the interface and its base interfaces at run time, so one build runs on both.
/// </summary>
internal static class InterfaceMethod
{
    public static Func<TService, TArg, TResult> Bind<TService, TArg, TResult>(string name)
    {
        var method = Find(typeof(TService), name, typeof(TArg))
            ?? throw new MissingMethodException(typeof(TService).FullName, name);
        // An open-instance delegate: dispatched like a direct interface call, without reflection per call, and an
        // exception from the service arrives as itself rather than wrapped in a TargetInvocationException.
        return method.CreateDelegate<Func<TService, TArg, TResult>>();
    }

    private static MethodInfo? Find(Type type, string name, Type argument) =>
        new[] { type }.Concat(type.GetInterfaces())
            .Select(t => t.GetMethod(name, [argument]))
            .FirstOrDefault(m => m is not null);
}
