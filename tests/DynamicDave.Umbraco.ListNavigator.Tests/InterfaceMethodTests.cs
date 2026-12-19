using DynamicDave.Umbraco.ListNavigator.Jump;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class InterfaceMethodTests
{
    public interface IBase<T>
    {
        T? Find(Guid key);
    }

    public interface IDerived : IBase<string>;

    private sealed class Service(Func<Guid, string?> find) : IDerived
    {
        public string? Find(Guid key) => find(key);
    }

    [Fact]
    public void Bind_calls_a_method_declared_on_a_base_interface()
    {
        var key = Guid.NewGuid();
        var find = InterfaceMethod.Bind<IDerived, Guid, string?>(nameof(IBase<string>.Find));

        Assert.Equal(key.ToString(), find(new Service(k => k.ToString()), key));
    }

    [Fact]
    public void Bind_lets_the_service_exception_through_unwrapped()
    {
        var find = InterfaceMethod.Bind<IDerived, Guid, string?>(nameof(IBase<string>.Find));

        var error = Assert.Throws<InvalidOperationException>(() => find(new Service(_ => throw new InvalidOperationException("boom")), Guid.Empty));
        Assert.Equal("boom", error.Message);
    }

    [Fact]
    public void Bind_throws_for_a_missing_method()
        => Assert.Throws<MissingMethodException>(() => InterfaceMethod.Bind<IDerived, Guid, string?>("Missing"));
}
