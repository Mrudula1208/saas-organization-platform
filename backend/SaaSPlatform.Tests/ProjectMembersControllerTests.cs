using Microsoft.AspNetCore.Mvc;
using Moq;
using SaaSPlatform.API.Controllers;
using SaaSPlatform.Application.DTOS.ProjectMembers;
using SaaSPlatform.Application.Interfaces;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class ProjectMembersControllerTests
    {
        private readonly Mock<IProjectMemberService> _members = new();
        private readonly Mock<IProjectService> _projects = new();
        private readonly ProjectMembersController _controller;

        public ProjectMembersControllerTests()
        {
            _controller = new ProjectMembersController(_members.Object, _projects.Object);
        }

        [Fact]
        public async Task GetMembers_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller);

            var result = await _controller.GetMembersByProject(Guid.NewGuid());

            Assert.IsType<UnauthorizedResult>(result.Result);
        }

        [Fact]
        public async Task GetMembers_WithTenantClaim_UsesClaimTenant()
        {
            var tenantId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _members.Setup(x => x.GetMembersByProjectAsync(projectId, tenantId))
                .ReturnsAsync(new List<ProjectMemberDto>());

            var result = await _controller.GetMembersByProject(projectId);

            Assert.IsType<OkObjectResult>(result.Result);
            _members.Verify(x => x.GetMembersByProjectAsync(projectId, tenantId), Times.Once);
        }

        [Fact]
        public async Task AddMember_UnknownProject_ReturnsNotFound()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid());
            _members.Setup(x => x.AddMemberAsync(It.IsAny<AddProjectMemberDto>(), It.IsAny<Guid>()))
                .ThrowsAsync(new KeyNotFoundException("Project not found in this tenant."));

            var result = await _controller.AddMember(new AddProjectMemberDto
            {
                ProjectId = Guid.NewGuid(),
                UserId = Guid.NewGuid()
            });

            var notFound = Assert.IsType<NotFoundObjectResult>(result.Result);
            Assert.Equal("Project not found in this tenant.", TestHelpers.ReadMessage(notFound.Value));
        }

        [Fact]
        public async Task AddMember_Valid_ReturnsCreated()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _members.Setup(x => x.AddMemberAsync(It.IsAny<AddProjectMemberDto>(), tenantId))
                .ReturnsAsync(new ProjectMemberDto { Id = Guid.NewGuid(), ProjectId = Guid.NewGuid(), UserId = Guid.NewGuid() });

            var result = await _controller.AddMember(new AddProjectMemberDto
            {
                ProjectId = Guid.NewGuid(),
                UserId = Guid.NewGuid()
            });

            Assert.IsType<CreatedAtActionResult>(result.Result);
        }

        [Fact]
        public async Task RemoveMember_UnknownMember_ReturnsNotFound()
        {
            TestHelpers.SetUser(_controller, tenantId: Guid.NewGuid());
            _members.Setup(x => x.RemoveMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>())).ReturnsAsync(false);

            var result = await _controller.RemoveMember(Guid.NewGuid());

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal("Project member not found.", TestHelpers.ReadMessage(notFound.Value));
        }

        [Fact]
        public async Task RemoveMember_OwnTenantMember_ReturnsNoContent()
        {
            var tenantId = Guid.NewGuid();
            var memberId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _members.Setup(x => x.RemoveMemberAsync(memberId, tenantId)).ReturnsAsync(true);

            var result = await _controller.RemoveMember(memberId);

            Assert.IsType<NoContentResult>(result);
        }

        [Fact]
        public async Task GetAllMembers_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller);

            var result = await _controller.GetAllMembers();

            Assert.IsType<UnauthorizedResult>(result.Result);
        }

        [Fact]
        public async Task GetAllMembers_WithTenantClaim_CallsGetAllMembersByTenantAsync()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _members.Setup(x => x.GetAllMembersByTenantAsync(tenantId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "Project Alpha", UserFullName = "Alice" }
                });

            var result = await _controller.GetAllMembers();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
            _members.Verify(x => x.GetAllMembersByTenantAsync(tenantId), Times.Once);
        }

        [Fact]
        public async Task GetAllMembers_WithProjectIdQueryParam_CallsGetMembersByProjectAsync()
        {
            var tenantId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _members.Setup(x => x.GetMembersByProjectAsync(projectId, tenantId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "Project Beta", UserFullName = "Bob" }
                });

            var result = await _controller.GetAllMembers(projectId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
            _members.Verify(x => x.GetMembersByProjectAsync(projectId, tenantId), Times.Once);
        }

        [Fact]
        public async Task GetAllMembers_AsMember_ReturnsScopedMembers()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");
            _members.Setup(x => x.GetMembersForMemberProjectsAsync(tenantId, userId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "Member Project", UserFullName = "Alice" }
                });

            var result = await _controller.GetAllMembers();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
            _members.Verify(x => x.GetMembersForMemberProjectsAsync(tenantId, userId), Times.Once);
        }

        [Fact]
        public async Task GetMembersByProject_AsMember_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetMembersByProject(projectId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetMembersByProject_AsMember_AssignedProject_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _members.Setup(x => x.GetMembersByProjectAsync(projectId, tenantId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "My Project", UserFullName = "Alice" }
                });

            var result = await _controller.GetMembersByProject(projectId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
        }

        [Fact]
        public async Task GetAllMembers_AsManager_ReturnsScopedMembers()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _members.Setup(x => x.GetMembersForMemberProjectsAsync(tenantId, userId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "Managed Project", UserFullName = "Alice" }
                });

            var result = await _controller.GetAllMembers();

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
            _members.Verify(x => x.GetMembersForMemberProjectsAsync(tenantId, userId), Times.Once);
        }

        [Fact]
        public async Task GetMembersByProject_AsManager_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetMembersByProject(projectId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetMembersByProject_AsManager_AssignedProject_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _members.Setup(x => x.GetMembersByProjectAsync(projectId, tenantId))
                .ReturnsAsync(new List<ProjectMemberDto>
                {
                    new() { Id = Guid.NewGuid(), ProjectName = "Managed Project", UserFullName = "Alice" }
                });

            var result = await _controller.GetMembersByProject(projectId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var list = Assert.IsAssignableFrom<IEnumerable<ProjectMemberDto>>(ok.Value);
            Assert.Single(list);
        }

        [Fact]
        public async Task AddMember_AsManager_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.AddMember(new AddProjectMemberDto
            {
                ProjectId = projectId,
                UserId = Guid.NewGuid()
            });

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _members.Verify(x => x.AddMemberAsync(It.IsAny<AddProjectMemberDto>(), It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task AddMember_AsManager_AssignedProject_ReturnsCreated()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _members.Setup(x => x.AddMemberAsync(It.IsAny<AddProjectMemberDto>(), tenantId))
                .ReturnsAsync(new ProjectMemberDto { Id = Guid.NewGuid(), ProjectId = projectId, UserId = Guid.NewGuid() });

            var result = await _controller.AddMember(new AddProjectMemberDto
            {
                ProjectId = projectId,
                UserId = Guid.NewGuid()
            });

            Assert.IsType<CreatedAtActionResult>(result.Result);
            _members.Verify(x => x.AddMemberAsync(It.Is<AddProjectMemberDto>(d => d.ProjectId == projectId), tenantId), Times.Once);
        }

        [Fact]
        public async Task RemoveMember_AsManager_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var memberId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _members.Setup(x => x.GetByIdAsync(memberId, tenantId))
                .ReturnsAsync(new ProjectMemberDto { Id = memberId, ProjectId = projectId, UserId = Guid.NewGuid() });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.RemoveMember(memberId);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _members.Verify(x => x.RemoveMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task RemoveMember_AsManager_AssignedProject_ReturnsNoContent()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var memberId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");
            _members.Setup(x => x.GetByIdAsync(memberId, tenantId))
                .ReturnsAsync(new ProjectMemberDto { Id = memberId, ProjectId = projectId, UserId = Guid.NewGuid() });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _members.Setup(x => x.RemoveMemberAsync(memberId, tenantId)).ReturnsAsync(true);

            var result = await _controller.RemoveMember(memberId);

            Assert.IsType<NoContentResult>(result);
            _members.Verify(x => x.RemoveMemberAsync(memberId, tenantId), Times.Once);
        }
    }
}
