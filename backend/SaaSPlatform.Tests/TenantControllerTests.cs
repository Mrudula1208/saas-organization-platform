using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using SaaSPlatform.API.Configurations;
using SaaSPlatform.API.Controllers;
using SaaSPlatform.Application.DTOS.Tenants;
using SaaSPlatform.Application.Interfaces;
using System;
using System.Threading.Tasks;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class TenantControllerTests
    {
        private readonly Mock<ITenantService> _tenants = new();
        private readonly Mock<IWebHostEnvironment> _environment = new();
        private readonly IOptions<StorageSettings> _storageSettings = Options.Create(new StorageSettings());
        private readonly TenantController _controller;

        public TenantControllerTests()
        {
            _controller = new TenantController(_tenants.Object, _environment.Object, _storageSettings);
        }

        [Fact]
        public async Task GetSettings_AsTenantAdmin_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin");
            _tenants.Setup(x => x.GetSettingsAsync(tenantId))
                .ReturnsAsync(new TenantSettingsDto { Name = "Acme Corp", Domain = "acme" });

            var result = await _controller.GetSettings();

            var ok = Assert.IsType<OkObjectResult>(result);
            _tenants.Verify(x => x.GetSettingsAsync(tenantId), Times.Once);
        }

        [Fact]
        public async Task GetSettings_AsManager_ReturnsForbidden()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "Manager");

            var result = await _controller.GetSettings();

            Assert.IsType<ForbidResult>(result);
            _tenants.Verify(x => x.GetSettingsAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task GetSettings_AsMember_ReturnsForbidden()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "Member");

            var result = await _controller.GetSettings();

            Assert.IsType<ForbidResult>(result);
            _tenants.Verify(x => x.GetSettingsAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task GetSettings_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller, role: "TenantAdmin"); // no tenant claim

            var result = await _controller.GetSettings();

            Assert.IsType<UnauthorizedObjectResult>(result);
            _tenants.Verify(x => x.GetSettingsAsync(It.IsAny<Guid>()), Times.Never);
        }
    }
}
