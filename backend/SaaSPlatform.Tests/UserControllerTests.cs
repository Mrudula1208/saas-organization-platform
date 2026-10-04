using Microsoft.AspNetCore.Mvc;
using Moq;
using SaaSPlatform.API.Controllers;
using SaaSPlatform.Application.DTOS;
using SaaSPlatform.Application.DTOS.Users;
using SaaSPlatform.Application.Interfaces;
using SaaSPlatform_Utility;
using SaaSPlatform_Model;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class UserControllerTests
    {
        private readonly Mock<IUserService> _users = new();
        private readonly UserController _controller;

        public UserControllerTests()
        {
            _controller = new UserController(_users.Object);
        }

        [Fact]
        public async Task GetUsers_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller); // authenticated but no tenant claim

            var result = await _controller.GetUsers();

            Assert.IsType<UnauthorizedResult>(result.Result);
            _users.Verify(x => x.GetUsersPage(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetUsers_WithTenantClaim_OnlyLoadsThatTenant()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin");
            _users.Setup(x => x.GetUsersPage(tenantId, null, null, null, 1, 20))
                .ReturnsAsync(new PagedResult<User>());

            var result = await _controller.GetUsers();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            Assert.IsType<PagedResult<User>>(ok.Value);
            _users.Verify(x => x.GetUsersPage(tenantId, null, null, null, 1, 20), Times.Once);
        }

        [Fact]
        public async Task GetUsers_AsSuperAdmin_CallsGetPlatformUsersPage()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, role: "SuperAdmin", tenantId: tenantId);
            _users.Setup(x => x.GetPlatformUsersPage("Alice", "TenantAdmin", null, 1, 20))
                .ReturnsAsync(new PagedResult<User>());

            var result = await _controller.GetUsers(search: "Alice", role: "TenantAdmin", isActive: null, page: 1, pageSize: 20);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            Assert.IsType<PagedResult<User>>(ok.Value);
            _users.Verify(x => x.GetPlatformUsersPage("Alice", "TenantAdmin", null, 1, 20), Times.Once);
        }

        [Fact]
        public async Task GetUsers_AsManager_ReturnsForbidden()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid(), role: "Manager");

            var result = await _controller.GetUsers();

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.GetUsersPage(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetUsers_AsMember_ReturnsForbidden()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid(), role: "Member");

            var result = await _controller.GetUsers();

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.GetUsersPage(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetUserById_UnknownUser_ReturnsNotFound()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid(), role: "TenantAdmin");
            _users.Setup(x => x.GetUserById(It.IsAny<Guid>())).ReturnsAsync((User?)null);

            var result = await _controller.GetUserById(Guid.NewGuid());

            var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<User>>(notFound.Value);
            Assert.False(body.Success);
            Assert.Equal("User not found", body.Message);
        }

        [Fact]
        public async Task GetUserById_AsManager_ReturnsForbidden()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid(), role: "Manager");

            var result = await _controller.GetUserById(Guid.NewGuid());

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.GetUserById(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task GetUserById_AsMember_ReturnsForbidden()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid(), role: "Member");

            var result = await _controller.GetUserById(Guid.NewGuid());

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.GetUserById(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task GetUserById_AsTenantAdmin_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin");
            _users.Setup(x => x.GetUserById(userId))
                .ReturnsAsync(new User { Id = userId, FullName = "Alice", TenantId = tenantId });

            var result = await _controller.GetUserById(userId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<User>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Alice", body.Data!.FullName);
        }

        [Fact]
        public async Task UpdateUser_UserFromAnotherTenant_ReturnsForbidden()
        {
            var callerTenant = Guid.NewGuid();
            var foreignUser = new User
            {
                Id = Guid.NewGuid(),
                FullName = "Other Tenant User",
                Email = "other@other.com",
                Role = "Member",
                TenantId = Guid.NewGuid() // different tenant
            };
            TestHelpers.SetUser(_controller, tenantId: callerTenant);
            _users.Setup(x => x.GetUserById(foreignUser.Id)).ReturnsAsync(foreignUser);

            var result = await _controller.UpdateUser(foreignUser.Id, new UpdateUserDto
            {
                Name = "Hacked",
                Email = "hacked@other.com",
                Role = "SuperAdmin"
            });

            // Tenant admins can never edit users of another tenant, not even to escalate the role.
            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.UpdateUser(It.IsAny<Guid>(), It.IsAny<User>()), Times.Never);
        }

        [Fact]
        public async Task ChangePassword_MismatchedPasswords_ReturnsBadRequestWithMessage()
        {
            TestHelpers.SetUser(_controller, userId: Guid.NewGuid());
            _users.Setup(x => x.ChangePasswordAsync(It.IsAny<Guid>(), It.IsAny<ChangePasswordDto>()))
                .ThrowsAsync(new InvalidOperationException("New password and confirmation do not match."));

            var result = await _controller.ChangePassword(new ChangePasswordDto
            {
                CurrentPassword = "current-1",
                NewPassword = "new-password-1",
                ConfirmPassword = "different"
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ApiResponse<object>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Equal("New password and confirmation do not match.", body.Message);
        }

        [Fact]
        public async Task ChangePassword_WrongCurrentPassword_ReturnsBadRequestWithMessage()
        {
            TestHelpers.SetUser(_controller, userId: Guid.NewGuid());
            _users.Setup(x => x.ChangePasswordAsync(It.IsAny<Guid>(), It.IsAny<ChangePasswordDto>()))
                .ThrowsAsync(new InvalidOperationException("Current password is incorrect."));

            var result = await _controller.ChangePassword(new ChangePasswordDto
            {
                CurrentPassword = "wrong",
                NewPassword = "new-password-1",
                ConfirmPassword = "new-password-1"
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ApiResponse<object>>(badRequest.Value);
            Assert.Equal("Current password is incorrect.", body.Message);
        }

        [Fact]
        public async Task ChangePassword_Success_ReturnsOk()
        {
            TestHelpers.SetUser(_controller, userId: Guid.NewGuid());
            _users.Setup(x => x.ChangePasswordAsync(It.IsAny<Guid>(), It.IsAny<ChangePasswordDto>()))
                .ReturnsAsync(true);

            var result = await _controller.ChangePassword(new ChangePasswordDto
            {
                CurrentPassword = "current-1",
                NewPassword = "new-password-1",
                ConfirmPassword = "new-password-1"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<ApiResponse<object>>(ok.Value);
            Assert.True(body.Success);
        }

        [Fact]
        public async Task GetProfile_MissingUserClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller); // no NameIdentifier claim

            var result = await _controller.GetProfile();

            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public async Task GetProfile_Success_ReturnsProfile()
        {
            var userId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, userId: userId);
            _users.Setup(x => x.GetProfileAsync(userId)).ReturnsAsync(new UserProfileDto
            {
                Id = userId,
                FullName = "Jane Doe",
                Email = "jane@tenant.com",
                Role = "TenantAdmin"
            });

            var result = await _controller.GetProfile();

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<ApiResponse<UserProfileDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Jane Doe", body.Data!.FullName);
        }

        [Fact]
        public async Task UpdateProfile_Success_ReturnsUpdatedProfile()
        {
            var userId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, userId: userId);
            _users.Setup(x => x.UpdateProfileAsync(userId, It.IsAny<UpdateProfileDto>())).ReturnsAsync(true);
            _users.Setup(x => x.GetProfileAsync(userId)).ReturnsAsync(new UserProfileDto
            {
                Id = userId,
                FullName = "Updated Name",
                Email = "jane@tenant.com",
                ProfileImageUrl = "https://example.com/avatar.png"
            });

            var result = await _controller.UpdateProfile(new UpdateProfileDto
            {
                FullName = "Updated Name",
                ProfileImageUrl = "https://example.com/avatar.png"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<ApiResponse<UserProfileDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Updated Name", body.Data!.FullName);
        }

        [Fact]
        public async Task ToggleStatus_UnknownUser_ReturnsNotFound()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid());
            _users.Setup(x => x.ToggleUserStatusAsync(It.IsAny<Guid>(), It.IsAny<bool>())).ReturnsAsync(false);

            var result = await _controller.ToggleStatus(Guid.NewGuid(), new ToggleStatusRequest { IsActive = false });

            Assert.IsType<NotFoundObjectResult>(result);
        }

        [Fact]
        public async Task ToggleStatus_OwnAccount_ReturnsBadRequest()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var result = await _controller.ToggleStatus(adminId, new ToggleStatusRequest { IsActive = false });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("cannot deactivate or delete their own active account", TestHelpers.ReadMessage(badRequest.Value));
            _users.Verify(x => x.ToggleUserStatusAsync(It.IsAny<Guid>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task DeleteUser_OwnAccount_ReturnsBadRequest()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var result = await _controller.DeleteUser(adminId);

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var body = Assert.IsType<ApiResponse<string>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Contains("cannot deactivate or delete their own active account", body.Message);
            _users.Verify(x => x.DeleteUser(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task UpdateUser_OwnAccount_CannotDeactivate()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);
            var adminUser = new User
            {
                Id = adminId,
                FullName = "Admin User",
                Email = "admin@tenant.com",
                Role = "TenantAdmin",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(adminId)).ReturnsAsync(adminUser);
            _users.Setup(x => x.UpdateUser(adminId, It.IsAny<User>())).ReturnsAsync(true);

            var result = await _controller.UpdateUser(adminId, new UpdateUserDto
            {
                Name = "Admin User",
                Email = "admin@tenant.com",
                Role = "TenantAdmin",
                IsActive = false // Trying to deactivate self via update
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<User>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Contains("cannot deactivate or delete their own active account", body.Message);
            _users.Verify(x => x.ToggleUserStatusAsync(adminId, false), Times.Never);
        }

        [Fact]
        public async Task UpdateUser_OwnAccount_CanUpdateAllowedProfileFields()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);
            var adminUser = new User
            {
                Id = adminId,
                FullName = "Old Admin Name",
                Email = "admin@tenant.com",
                Role = "TenantAdmin",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(adminId)).ReturnsAsync(adminUser);
            _users.Setup(x => x.UpdateUser(adminId, It.IsAny<User>())).ReturnsAsync(true);

            var result = await _controller.UpdateUser(adminId, new UpdateUserDto
            {
                Name = "Updated Admin Name",
                Email = "admin@tenant.com",
                Role = "TenantAdmin",
                IsActive = true
            });

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<User>>(ok.Value);
            Assert.True(body.Success);
            _users.Verify(x => x.UpdateUser(adminId, It.Is<User>(u => u.FullName == "Updated Admin Name")), Times.Once);
        }

        [Fact]
        public async Task NonSuperAdmin_CannotAssignSuperAdminRole()
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);
            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Member User",
                Email = "member@tenant.com",
                Role = "Member",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);

            var result = await _controller.UpdateUser(targetUserId, new UpdateUserDto
            {
                Name = "Member User",
                Email = "member@tenant.com",
                Role = "SuperAdmin" // Privilege escalation attempt
            });

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.UpdateUser(It.IsAny<Guid>(), It.IsAny<User>()), Times.Never);
        }

        [Fact]
        public async Task ManageOtherEligibleUser_SucceedsNormally()
        {
            var adminId = Guid.NewGuid();
            var otherUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var otherUser = new User
            {
                Id = otherUserId,
                FullName = "Other User",
                Email = "other@tenant.com",
                Role = "Member",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(otherUserId)).ReturnsAsync(otherUser);
            _users.Setup(x => x.ToggleUserStatusAsync(otherUserId, false)).ReturnsAsync(true);
            _users.Setup(x => x.DeleteUser(otherUserId)).ReturnsAsync(true);

            // 1. Toggle status of other user works
            var toggleResult = await _controller.ToggleStatus(otherUserId, new ToggleStatusRequest { IsActive = false });
            Assert.IsType<OkObjectResult>(toggleResult);
            _users.Verify(x => x.ToggleUserStatusAsync(otherUserId, false), Times.Once);

            // 2. Delete other user works
            var deleteResult = await _controller.DeleteUser(otherUserId);
            var okDelete = Assert.IsType<OkObjectResult>(deleteResult);
            var body = Assert.IsType<ApiResponse<string>>(okDelete.Value);
            Assert.True(body.Success);
            _users.Verify(x => x.DeleteUser(otherUserId), Times.Once);
        }

        [Fact]
        public void GetAvailableRoles_AsSuperAdmin_ReturnsAllKnownRoles()
        {
            TestHelpers.SetUser(_controller, role: "SuperAdmin");

            var result = _controller.GetAvailableRoles();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<IEnumerable<string>>>(ok.Value);
            Assert.True(body.Success);
            Assert.NotNull(body.Data);
            Assert.Contains("SuperAdmin", body.Data!);
            Assert.Contains("TenantAdmin", body.Data!);
            Assert.Contains("Manager", body.Data!);
            Assert.Contains("Member", body.Data!);
        }

        [Fact]
        public void GetAvailableRoles_AsTenantAdmin_ExcludesSuperAdmin()
        {
            TestHelpers.SetUser(_controller, role: "TenantAdmin", tenantId: Guid.NewGuid());

            var result = _controller.GetAvailableRoles();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<IEnumerable<string>>>(ok.Value);
            Assert.True(body.Success);
            Assert.NotNull(body.Data);
            Assert.DoesNotContain("SuperAdmin", body.Data!);
            Assert.Contains("TenantAdmin", body.Data!);
            Assert.Contains("Manager", body.Data!);
            Assert.Contains("Member", body.Data!);
        }

        [Fact]
        public async Task AssignRole_AuthorizedTenantAdmin_UpdatesRoleSuccessfully()
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Bob Developer",
                Email = "bob@tenant.com",
                Role = "Member",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);
            _users.Setup(x => x.UpdateUserRoleAsync(targetUserId, "Manager")).ReturnsAsync(true);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = "Manager" });

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<object>>(ok.Value);
            Assert.True(body.Success);
            _users.Verify(x => x.UpdateUserRoleAsync(targetUserId, "Manager"), Times.Once);
        }

        [Fact]
        public async Task AssignRole_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller); // no tenant

            var result = await _controller.AssignRole(Guid.NewGuid(), new AssignRoleDto { Role = "Manager" });

            Assert.IsType<UnauthorizedResult>(result.Result);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task AssignRole_TargetUserNotFound_ReturnsNotFound()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);
            _users.Setup(x => x.GetUserById(It.IsAny<Guid>())).ReturnsAsync((User?)null);

            var result = await _controller.AssignRole(Guid.NewGuid(), new AssignRoleDto { Role = "Manager" });

            var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<object>>(notFound.Value);
            Assert.False(body.Success);
            Assert.Equal("User not found", body.Message);
        }

        [Fact]
        public async Task AssignRole_CrossTenant_ReturnsForbidden()
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var callerTenant = Guid.NewGuid();
            var otherTenant = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: callerTenant, role: "TenantAdmin", userId: adminId);

            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Foreign User",
                Email = "foreign@other.com",
                Role = "Member",
                TenantId = otherTenant
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = "Manager" });

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task AssignRole_SuperAdminRoleByTenantAdmin_ReturnsForbidden()
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Member User",
                Email = "member@tenant.com",
                Role = "Member",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = "SuperAdmin" });

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task AssignRole_ModifySuperAdminUserByTenantAdmin_ReturnsForbidden()
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Platform Super Admin",
                Email = "super@platform.com",
                Role = "SuperAdmin",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = "Member" });

            Assert.IsType<ForbidResult>(result.Result);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task AssignRole_OwnAccount_ReturnsBadRequest()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var result = await _controller.AssignRole(adminId, new AssignRoleDto { Role = "Member" });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<object>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Equal("Users cannot modify their own role.", body.Message);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Theory]
        [InlineData("InvalidRole")]
        [InlineData("Guest")]
        [InlineData("Hacker")]
        [InlineData("")]
        public async Task AssignRole_InvalidRoleName_ReturnsBadRequest(string invalidRole)
        {
            var adminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = invalidRole });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<object>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Contains("Invalid role", body.Message);
            _users.Verify(x => x.UpdateUserRoleAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task UpdateUser_AttemptToChangeOwnRole_ReturnsBadRequest()
        {
            var adminId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, role: "TenantAdmin", userId: adminId);

            var adminUser = new User
            {
                Id = adminId,
                FullName = "Admin Name",
                Email = "admin@tenant.com",
                Role = "TenantAdmin",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(adminId)).ReturnsAsync(adminUser);

            var result = await _controller.UpdateUser(adminId, new UpdateUserDto
            {
                Name = "Admin Name",
                Email = "admin@tenant.com",
                Role = "Member" // Attempting to demote self
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<User>>(badRequest.Value);
            Assert.False(body.Success);
            Assert.Equal("Users cannot modify their own role.", body.Message);
            _users.Verify(x => x.UpdateUser(It.IsAny<Guid>(), It.IsAny<User>()), Times.Never);
        }

        [Fact]
        public async Task AssignRole_AsSuperAdmin_CanAssignAnyRole()
        {
            var superAdminId = Guid.NewGuid();
            var targetUserId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, role: "SuperAdmin", userId: superAdminId);

            var targetUser = new User
            {
                Id = targetUserId,
                FullName = "Target User",
                Email = "target@tenant.com",
                Role = "Member",
                TenantId = tenantId
            };
            _users.Setup(x => x.GetUserById(targetUserId)).ReturnsAsync(targetUser);
            _users.Setup(x => x.UpdateUserRoleAsync(targetUserId, "TenantAdmin")).ReturnsAsync(true);

            var result = await _controller.AssignRole(targetUserId, new AssignRoleDto { Role = "TenantAdmin" });

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var body = Assert.IsType<ApiResponse<object>>(ok.Value);
            Assert.True(body.Success);
            _users.Verify(x => x.UpdateUserRoleAsync(targetUserId, "TenantAdmin"), Times.Once);
        }
    }
}
