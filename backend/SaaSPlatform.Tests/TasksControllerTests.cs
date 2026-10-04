using Microsoft.AspNetCore.Mvc;
using Moq;
using SaaSPlatform.API.Controllers;
using SaaSPlatform.Application.DTOS;
using SaaSPlatform.Application.DTOS.Tasks;
using SaaSPlatform.Application.Interfaces;
using SaaSPlatform.Domain.Entities;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class TasksControllerTests
    {
        private readonly Mock<ITaskService> _tasks = new();
        private readonly Mock<IProjectService> _projects = new();
        private readonly TasksController _controller;

        public TasksControllerTests()
        {
            _controller = new TasksController(_tasks.Object, _projects.Object);
        }

        [Fact]
        public async Task GetAllTasks_MissingTenantClaim_ReturnsUnauthorized()
        {
            TestHelpers.SetUser(_controller);

            var result = await _controller.GetAllTasks();

            Assert.IsType<UnauthorizedResult>(result.Result);
            _tasks.Verify(x => x.GetTasksPage(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetAllTasks_WithTenantClaim_OnlyLoadsThatTenant()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _tasks.Setup(x => x.GetTasksPage(tenantId, null, null, null, 1, 20)).ReturnsAsync(new PagedResult<TaskItem>());

            var result = await _controller.GetAllTasks();

            Assert.IsType<OkObjectResult>(result.Result);
            _tasks.Verify(x => x.GetTasksPage(tenantId, null, null, null, 1, 20), Times.Once);
        }

        [Fact]
        public async Task Create_TenantIdComesFromClaimNotBody()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);

            // The client tries to create the task under another tenant.
            var dto = new CreateTaskDto { Name = "Write spec", TenantId = Guid.NewGuid() };
            _tasks.Setup(x => x.CreateAsync(It.IsAny<CreateTaskDto>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), Name = dto.Name, TenantId = tenantId });

            var result = await _controller.Create(dto);

            Assert.IsType<CreatedAtActionResult>(result.Result);
            _tasks.Verify(
                x => x.CreateAsync(It.Is<CreateTaskDto>(d => d.TenantId == tenantId)),
                Times.Once);
        }

        [Fact]
        public async Task GetById_TaskFromAnotherTenant_ReturnsNotFound()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _tasks.Setup(x => x.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() });

            var result = await _controller.GetById(Guid.NewGuid());

            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        public async Task UpdateStatus_TaskFromAnotherTenant_ReturnsNotFound()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            // Another tenant's task must not even be visible for status changes.
            _tasks.Setup(x => x.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() });

            var result = await _controller.UpdateStatus(Guid.NewGuid(), new UpdateTaskStatusDto { Status = "Completed" });

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal("Task not found.", TestHelpers.ReadMessage(notFound.Value));
            _tasks.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task UpdateStatus_OwnTask_UpdatesAndReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId });
            _tasks.Setup(x => x.UpdateStatusAsync(taskId, "Completed")).ReturnsAsync(true);

            var result = await _controller.UpdateStatus(taskId, new UpdateTaskStatusDto { Status = "Completed" });

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.True(TestHelpers.ReadMessage(ok.Value)?.Contains("updated") == true);
        }

        [Fact]
        public async Task Update_TaskFromAnotherTenant_ReturnsNotFound()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _tasks.Setup(x => x.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() });

            var result = await _controller.Update(Guid.NewGuid(), new UpdateTaskDto { Name = "Hacked" });

            Assert.IsType<NotFoundResult>(result);
            _tasks.Verify(x => x.UpdateAsync(It.IsAny<Guid>(), It.IsAny<UpdateTaskDto>()), Times.Never);
        }

        [Fact]
        public async Task Delete_TaskFromAnotherTenant_ReturnsNotFound()
        {
            var tenantId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId);
            _tasks.Setup(x => x.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() });

            var result = await _controller.Delete(Guid.NewGuid());

            Assert.IsType<NotFoundResult>(result);
            _tasks.Verify(x => x.DeleteAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task GetAllTasks_AsMember_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetAllTasks(projectId: projectId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetAllTasks_AsMember_AssignedProject_PassesMemberUserId()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.GetTasksPage(tenantId, projectId, null, null, 1, 20, null, userId))
                .ReturnsAsync(new PagedResult<TaskItem>());

            var result = await _controller.GetAllTasks(projectId: projectId);

            Assert.IsType<OkObjectResult>(result.Result);
            _tasks.Verify(x => x.GetTasksPage(tenantId, projectId, null, null, 1, 20, null, userId), Times.Once);
        }

        [Fact]
        public async Task GetById_AsMember_UnassignedTaskAndProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId, AssignedUserId = Guid.NewGuid() });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetById(taskId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetById_AsMember_AssignedTask_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId, AssignedUserId = userId });

            var result = await _controller.GetById(taskId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var task = Assert.IsType<TaskItem>(ok.Value);
            Assert.Equal(taskId, task.Id);
        }

        [Fact]
        public async Task UpdateStatus_AsMember_OtherUserTask_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Member");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, AssignedUserId = Guid.NewGuid() });

            var result = await _controller.UpdateStatus(taskId, new UpdateTaskStatusDto { Status = "Completed" });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetAllTasks_AsManager_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetAllTasks(projectId: projectId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetAllTasks_AsManager_AssignedProject_PassesManagerUserId()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.GetTasksPage(tenantId, projectId, null, null, 1, 20, null, userId))
                .ReturnsAsync(new PagedResult<TaskItem>());

            var result = await _controller.GetAllTasks(projectId: projectId);

            Assert.IsType<OkObjectResult>(result.Result);
            _tasks.Verify(x => x.GetTasksPage(tenantId, projectId, null, null, 1, 20, null, userId), Times.Once);
        }

        [Fact]
        public async Task GetById_AsManager_TaskInUnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.GetById(taskId);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
        }

        [Fact]
        public async Task GetById_AsManager_TaskInAssignedProject_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);

            var result = await _controller.GetById(taskId);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var task = Assert.IsType<TaskItem>(ok.Value);
            Assert.Equal(taskId, task.Id);
        }

        [Fact]
        public async Task Create_AsManager_UnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.Create(new CreateTaskDto { Name = "New Task", ProjectId = projectId });

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _tasks.Verify(x => x.CreateAsync(It.IsAny<CreateTaskDto>()), Times.Never);
        }

        [Fact]
        public async Task Create_AsManager_AssignedProject_ReturnsCreated()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.CreateAsync(It.IsAny<CreateTaskDto>()))
                .ReturnsAsync(new TaskItem { Id = Guid.NewGuid(), Name = "New Task", TenantId = tenantId, ProjectId = projectId });

            var result = await _controller.Create(new CreateTaskDto { Name = "New Task", ProjectId = projectId });

            Assert.IsType<CreatedAtActionResult>(result.Result);
            _tasks.Verify(x => x.CreateAsync(It.Is<CreateTaskDto>(d => d.ProjectId == projectId && d.TenantId == tenantId)), Times.Once);
        }

        [Fact]
        public async Task Update_AsManager_TaskInUnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.Update(taskId, new UpdateTaskDto { Name = "Updated Task" });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _tasks.Verify(x => x.UpdateAsync(It.IsAny<Guid>(), It.IsAny<UpdateTaskDto>()), Times.Never);
        }

        [Fact]
        public async Task Update_AsManager_TaskInAssignedProject_ReturnsNoContent()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.UpdateAsync(taskId, It.IsAny<UpdateTaskDto>())).Returns(Task.CompletedTask);

            var result = await _controller.Update(taskId, new UpdateTaskDto { Name = "Updated Task" });

            Assert.IsType<NoContentResult>(result);
            _tasks.Verify(x => x.UpdateAsync(taskId, It.IsAny<UpdateTaskDto>()), Times.Once);
        }

        [Fact]
        public async Task UpdateStatus_AsManager_TaskInUnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.UpdateStatus(taskId, new UpdateTaskStatusDto { Status = "In Progress" });

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _tasks.Verify(x => x.UpdateStatusAsync(It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task UpdateStatus_AsManager_TaskInAssignedProject_ReturnsOk()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.UpdateStatusAsync(taskId, "In Progress")).ReturnsAsync(true);

            var result = await _controller.UpdateStatus(taskId, new UpdateTaskStatusDto { Status = "In Progress" });

            var ok = Assert.IsType<OkObjectResult>(result);
            Assert.True(TestHelpers.ReadMessage(ok.Value)?.Contains("updated") == true);
            _tasks.Verify(x => x.UpdateStatusAsync(taskId, "In Progress"), Times.Once);
        }

        [Fact]
        public async Task Delete_AsManager_TaskInUnassignedProject_Returns403()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(false);

            var result = await _controller.Delete(taskId);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden, objectResult.StatusCode);
            _tasks.Verify(x => x.DeleteAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task Delete_AsManager_TaskInAssignedProject_ReturnsNoContent()
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var projectId = Guid.NewGuid();
            TestHelpers.SetUser(_controller, tenantId: tenantId, userId: userId, role: "Manager");

            _tasks.Setup(x => x.GetByIdAsync(taskId))
                .ReturnsAsync(new TaskItem { Id = taskId, TenantId = tenantId, ProjectId = projectId });
            _projects.Setup(x => x.IsUserAssignedToProjectAsync(projectId, userId)).ReturnsAsync(true);
            _tasks.Setup(x => x.DeleteAsync(taskId)).Returns(Task.CompletedTask);

            var result = await _controller.Delete(taskId);

            Assert.IsType<NoContentResult>(result);
            _tasks.Verify(x => x.DeleteAsync(taskId), Times.Once);
        }
    }
}
