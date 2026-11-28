using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SaaSPlatform.Domain.Entities;
using SaaSPlatform.Infrastructure;
using SaaSPlatform.Infrastructure.Data;
using SaaSPlatform_Model;
using SaaSPlatform_Model.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class SeedDataTests
    {
        private ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            return new ApplicationDbContext(options);
        }

        private IConfiguration CreateConfiguration(Dictionary<string, string?> inMemorySettings)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(inMemorySettings)
                .Build();
        }

        [Fact]
        public async Task SeedData_ExistingAdmin_DoesNotOverwritePasswordOrFields()
        {
            using var context = CreateDbContext();
            var systemTenantId = Guid.Parse("dddd1111-2222-3333-4444-555566667777");
            var superAdminId = Guid.Parse("aaaa1111-2222-3333-4444-555566667777");
            var customPasswordHash = "$2a$11$existingCustomPasswordHash123456789012345678901234567";

            // Pre-seed an existing SuperAdmin with custom details
            var existingUser = new User
            {
                Id = superAdminId,
                FullName = "Pre-Existing Admin",
                Email = "admin@saas.com",
                PasswordHash = customPasswordHash,
                Role = "SuperAdmin",
                TenantId = systemTenantId,
                IsActive = true,
                CreatedAt = DateTime.UtcNow.AddYears(-1),
                LastLogin = DateTime.UtcNow.AddDays(-5)
            };
            context.Users.Add(existingUser);
            await context.SaveChangesAsync();

            // Run initialization in Production mode
            await SeedData.Initialize(context, null, isDevelopment: false);

            // Run initialization in Development mode (with default configuration)
            await SeedData.Initialize(context, null, isDevelopment: true);

            var admin = await context.Users.FirstAsync(u => u.Id == superAdminId);
            Assert.Equal(customPasswordHash, admin.PasswordHash);
            Assert.Equal("Pre-Existing Admin", admin.FullName);
            Assert.Equal("SuperAdmin", admin.Role);
            Assert.True(admin.IsActive);
        }

        [Fact]
        public async Task SeedData_Production_FreshDb_NoSecret_DoesNotCreateAdmin()
        {
            using var context = CreateDbContext();
            var emptyConfig = CreateConfiguration(new Dictionary<string, string?>());

            await SeedData.Initialize(context, emptyConfig, isDevelopment: false);

            var adminExists = await context.Users.AnyAsync(u => u.Email == "admin@saas.com");
            Assert.False(adminExists);
        }

        [Fact]
        public async Task SeedData_Production_FreshDb_WithSecret_ProvisionsSecureAdmin()
        {
            using var context = CreateDbContext();
            var securePassword = "P@ssw0rd_Production_Secure_2026!";
            var config = CreateConfiguration(new Dictionary<string, string?>
            {
                ["Seed:AdminPassword"] = securePassword
            });

            await SeedData.Initialize(context, config, isDevelopment: false);

            var admin = await context.Users.FirstOrDefaultAsync(u => u.Email == "admin@saas.com");
            Assert.NotNull(admin);
            Assert.True(BCrypt.Net.BCrypt.Verify(securePassword, admin.PasswordHash));
            Assert.False(BCrypt.Net.BCrypt.Verify("admin123", admin.PasswordHash));
        }

        [Fact]
        public async Task SeedData_Development_FreshDb_NoSecret_ProvisionsDevAdmin()
        {
            using var context = CreateDbContext();

            await SeedData.Initialize(context, null, isDevelopment: true);

            var admin = await context.Users.FirstOrDefaultAsync(u => u.Email == "admin@saas.com");
            Assert.NotNull(admin);
            Assert.True(BCrypt.Net.BCrypt.Verify("admin123", admin.PasswordHash));
        }

        [Fact]
        public async Task SeedData_ReferenceData_AlwaysSeedsPlansAndHostTenantIdempotently()
        {
            using var context = CreateDbContext();

            // First run
            await SeedData.Initialize(context, null, isDevelopment: false);
            // Second run (simulating application restart)
            await SeedData.Initialize(context, null, isDevelopment: false);

            var planCount = await context.SubscriptionPlans.CountAsync();
            Assert.Equal(3, planCount);

            var systemTenantId = Guid.Parse("dddd1111-2222-3333-4444-555566667777");
            var systemTenant = await context.Tenants.FirstOrDefaultAsync(t => t.Id == systemTenantId);
            Assert.NotNull(systemTenant);
            Assert.Equal("Platform Operations", systemTenant.Name);
        }
    }
}
