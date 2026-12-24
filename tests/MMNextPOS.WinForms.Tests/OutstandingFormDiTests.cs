using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using Moq;

namespace MMNextPOS.WinForms.Tests
{
    public class OutstandingFormDiTests
    {
        [Fact]
        public void OutstandingForm_ValidateOnBuild_NoAmbiguousConstructor()
        {
            // Regression: OutstandingForm had two constructors the container
            // could not choose between —
            // (IOutstandingService, ISupplierService, bool) and
            // (IOutstandingService, ICustomerService, bool) — so
            // ValidateOnBuild crashed the app at startup. The form now has a
            // single [ActivatorUtilitiesConstructor] taking both services.
            var services = new ServiceCollection();
            services.AddSingleton(Mock.Of<IOutstandingService>());
            services.AddSingleton(Mock.Of<ISupplierService>());
            services.AddSingleton(Mock.Of<ICustomerService>());
            services.AddTransient<OutstandingForm>();

            using var provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = false });

            Assert.NotNull(provider.GetRequiredService<OutstandingForm>());
        }
    }
}
