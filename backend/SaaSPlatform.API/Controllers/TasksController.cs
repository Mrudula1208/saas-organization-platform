using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaaSPlatform.API.Extensions;
using SaaSPlatform.Application.DTOS;
using SaaSPlatform.Application.DTOS.Tasks;
using SaaSPlatform.Application.Interfaces;
using SaaSPlatform.Domain.Entities;
using System;
using System.Threading.Tasks;

namespace SaaSPlatform.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class TasksController : ControllerBase
    {
        private readonly ITaskService _taskService;
        private readonly IProjectService? _projectService;
        private readonly INotificationService? _notificationService;

        public TasksController(
            ITaskService taskService,
            IProjectService? projectService = null,
            INotificationService? notificationService = null)
        {
            _taskService = taskService;
            _projectService = projectService;
            _notificationService = notificationService;
        }

        [HttpGet]
        public async Task<ActionResult<PagedResult<TaskItem>>> GetAllTasks(
            [FromQuery] Guid? projectId = null,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null,
            [FromQuery] Guid? assignedUserId = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isRestricted = string.Equals(User.GetRole(), "Member", StringComparison.OrdinalIgnoreCase)
                || string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            var userId = User.GetUserId();

            if (isRestricted && userId.HasValue && projectId.HasValue && _projectService != null)
            {
                var isAssigned = await _projectService.IsUserAssignedToProjectAsync(projectId.Value, userId.Value);
                if (!isAssigned)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this project." });
                }
            }

            var memberUserId = isRestricted ? userId : null;

            page = Math.Max(page, 1);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var tasks = (assignedUserId.HasValue || memberUserId.HasValue)
                ? await _taskService.GetTasksPage(tenantId.Value, projectId, status, search, page, pageSize, assignedUserId, memberUserId)
                : await _taskService.GetTasksPage(tenantId.Value, projectId, status, search, page, pageSize);
            return Ok(tasks);
        }

        [HttpGet("summary")]
        public async Task<ActionResult<SaaSPlatform.Application.DTOS.Tasks.TaskSummaryDto>> GetTaskSummary([FromQuery] Guid? projectId = null)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isRestricted = string.Equals(User.GetRole(), "Member", StringComparison.OrdinalIgnoreCase)
                || string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            var userId = User.GetUserId();

            if (isRestricted && userId.HasValue && projectId.HasValue && _projectService != null)
            {
                var isAssigned = await _projectService.IsUserAssignedToProjectAsync(projectId.Value, userId.Value);
                if (!isAssigned)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this project." });
                }
            }

            var memberUserId = isRestricted ? userId : null;
            var summary = memberUserId.HasValue
                ? await _taskService.GetTaskSummaryAsync(tenantId.Value, projectId, memberUserId.Value, null)
                : await _taskService.GetTaskSummaryAsync(tenantId.Value, projectId);
            return Ok(summary);
        }

        [HttpPatch("{id}/status")]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdateTaskStatusDto dto)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var existing = await _taskService.GetByIdAsync(id);
            if (existing == null || (existing.TenantId != tenantId.Value && !User.IsSuperAdmin()))
            {
                return NotFound(new { success = false, message = "Task not found." });
            }

            var userRole = User.GetRole();
            var userId = User.GetUserId();
            if (string.Equals(userRole, "Member", StringComparison.OrdinalIgnoreCase) && existing.AssignedUserId != userId)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Members can only update the status of their own assigned tasks." });
            }

            if (string.Equals(userRole, "Manager", StringComparison.OrdinalIgnoreCase) && _projectService != null)
            {
                if (userId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(existing.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to update tasks in this project." });
                    }
                }
            }

            var result = await _taskService.UpdateStatusAsync(id, dto.Status);
            if (!result)
            {
                return NotFound(new { success = false, message = "Task not found." });
            }

            if (_notificationService != null)
            {
                try
                {
                    await _notificationService.CreateAsync(tenantId.Value, $"Task '{existing.Name}' status updated to {dto.Status}.");
                }
                catch { /* Notification logging should not fail status update */ }
            }

            return Ok(new { success = true, message = "Task status updated." });
        }

        [HttpGet("single/{Id}")]
        public async Task<ActionResult<TaskItem>> GetById(Guid Id)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var task = await _taskService.GetByIdAsync(Id);
            if (task == null || (task.TenantId != tenantId.Value && !User.IsSuperAdmin()))
                return NotFound();

            var userRole = User.GetRole();
            var isMember = string.Equals(userRole, "Member", StringComparison.OrdinalIgnoreCase);
            var isManager = string.Equals(userRole, "Manager", StringComparison.OrdinalIgnoreCase);
            var userId = User.GetUserId();

            if (isMember)
            {
                if (userId.HasValue && task.AssignedUserId != userId.Value)
                {
                    if (_projectService != null)
                    {
                        var isAssigned = await _projectService.IsUserAssignedToProjectAsync(task.ProjectId, userId.Value);
                        if (!isAssigned)
                        {
                            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this task." });
                        }
                    }
                    else
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this task." });
                    }
                }
            }
            else if (isManager)
            {
                if (userId.HasValue && _projectService != null)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(task.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this task." });
                    }
                }
            }

            return Ok(task);
        }

        [HttpPost]
        [Authorize(Roles = "SuperAdmin,TenantAdmin,Manager")]
        public async Task<ActionResult<TaskItem>> Create(CreateTaskDto dto)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isManager = string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            if (isManager && _projectService != null)
            {
                var currentUserId = User.GetUserId();
                if (currentUserId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(dto.ProjectId, currentUserId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to create tasks in this project." });
                    }
                }
            }

            dto.TenantId = tenantId.Value;
            if (string.IsNullOrWhiteSpace(dto.Name) && !string.IsNullOrWhiteSpace(dto.Title))
            {
                dto.Name = dto.Title;
            }
            if (string.IsNullOrWhiteSpace(dto.Title) && !string.IsNullOrWhiteSpace(dto.Name))
            {
                dto.Title = dto.Name;
            }
            if (dto.AssignedUserId == Guid.Empty)
            {
                var currentUserId = User.GetUserId();
                if (currentUserId.HasValue)
                {
                    dto.AssignedUserId = currentUserId.Value;
                }
            }

            try
            {
                var task = await _taskService.CreateAsync(dto);

                if (_notificationService != null)
                {
                    try
                    {
                        await _notificationService.CreateAsync(tenantId.Value, $"New task '{task.Name}' was created.");
                    }
                    catch { /* Safe catch */ }
                }

                // Clear navigation references to avoid a JSON reference cycle
                task.Project = null!;
                task.AssignedUser = null!;

                return CreatedAtAction(nameof(GetById), new { id = task.Id }, task);
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "SuperAdmin,TenantAdmin,Manager")]
        public async Task<IActionResult> Update(Guid Id, UpdateTaskDto dto)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var existing = await _taskService.GetByIdAsync(Id);
            if (existing == null || (existing.TenantId != tenantId.Value && !User.IsSuperAdmin()))
                return NotFound();

            var isManager = string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            if (isManager && _projectService != null)
            {
                var userId = User.GetUserId();
                if (userId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(existing.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to edit tasks in this project." });
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(dto.Name) && !string.IsNullOrWhiteSpace(dto.Title))
            {
                dto.Name = dto.Title;
            }

            try
            {
                await _taskService.UpdateAsync(Id, dto);

                if (_notificationService != null)
                {
                    try
                    {
                        await _notificationService.CreateAsync(tenantId.Value, $"Task '{existing.Name}' details were updated.");
                    }
                    catch { /* Safe catch */ }
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "SuperAdmin,TenantAdmin,Manager")]
        public async Task<IActionResult> Delete(Guid Id)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var existing = await _taskService.GetByIdAsync(Id);
            if (existing == null || (existing.TenantId != tenantId.Value && !User.IsSuperAdmin()))
                return NotFound();

            var isManager = string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            if (isManager && _projectService != null)
            {
                var userId = User.GetUserId();
                if (userId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(existing.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to delete tasks in this project." });
                    }
                }
            }

            await _taskService.DeleteAsync(Id);

            if (_notificationService != null)
            {
                try
                {
                    await _notificationService.CreateAsync(tenantId.Value, $"Task '{existing.Name}' was deleted.");
                }
                catch { /* Safe catch */ }
            }

            return NoContent();
        }
    }

    public class UpdateTaskStatusDto
    {
        public string Status { get; set; } = string.Empty;
    }
}