using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SaaSPlatform.API.Extensions;
using SaaSPlatform.Application.DTOS.ProjectMembers;
using SaaSPlatform.Application.Interfaces;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SaaSPlatform.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ProjectMembersController : ControllerBase
    {
        private readonly IProjectMemberService _projectMemberService;
        private readonly IProjectService? _projectService;

        public ProjectMembersController(
            IProjectMemberService projectMemberService,
            IProjectService? projectService = null)
        {
            _projectMemberService = projectMemberService;
            _projectService = projectService;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ProjectMemberDto>>> GetAllMembers([FromQuery] Guid? projectId = null)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isRestricted = string.Equals(User.GetRole(), "Member", StringComparison.OrdinalIgnoreCase)
                || string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            var userId = User.GetUserId();

            if (projectId.HasValue && projectId.Value != Guid.Empty)
            {
                if (isRestricted && userId.HasValue && _projectService != null)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(projectId.Value, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this project." });
                    }
                }

                var projectMembers = await _projectMemberService.GetMembersByProjectAsync(projectId.Value, tenantId.Value);
                return Ok(projectMembers);
            }

            if (isRestricted && userId.HasValue)
            {
                var scopedMembers = await _projectMemberService.GetMembersForMemberProjectsAsync(tenantId.Value, userId.Value);
                return Ok(scopedMembers);
            }

            var allMembers = await _projectMemberService.GetAllMembersByTenantAsync(tenantId.Value);
            return Ok(allMembers);
        }

        [HttpGet("project/{projectId}")]
        public async Task<ActionResult<IEnumerable<ProjectMemberDto>>> GetMembersByProject(Guid projectId)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isRestricted = string.Equals(User.GetRole(), "Member", StringComparison.OrdinalIgnoreCase)
                || string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            var userId = User.GetUserId();

            if (isRestricted && userId.HasValue && _projectService != null)
            {
                var isAssigned = await _projectService.IsUserAssignedToProjectAsync(projectId, userId.Value);
                if (!isAssigned)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to this project." });
                }
            }

            var members = await _projectMemberService.GetMembersByProjectAsync(projectId, tenantId.Value);
            return Ok(members);
        }

        [HttpPost]
        [Authorize(Roles = "SuperAdmin,TenantAdmin,Manager")]
        public async Task<ActionResult<ProjectMemberDto>> AddMember([FromBody] AddProjectMemberDto dto)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isManager = string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            if (isManager && _projectService != null)
            {
                var userId = User.GetUserId();
                if (userId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(dto.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to manage members of this project." });
                    }
                }
            }

            try
            {
                var member = await _projectMemberService.AddMemberAsync(dto, tenantId.Value);
                return CreatedAtAction(nameof(GetMembersByProject), new { projectId = member.ProjectId }, member);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { success = false, message = ex.Message });
            }
        }

        [HttpDelete("{memberId}")]
        [Authorize(Roles = "SuperAdmin,TenantAdmin,Manager")]
        public async Task<IActionResult> RemoveMember(Guid memberId)
        {
            var tenantId = User.GetTenantId();
            if (tenantId == null) return Unauthorized();

            var isManager = string.Equals(User.GetRole(), "Manager", StringComparison.OrdinalIgnoreCase);
            if (isManager && _projectService != null)
            {
                var existing = await _projectMemberService.GetByIdAsync(memberId, tenantId.Value);
                if (existing == null)
                    return NotFound(new { success = false, message = "Project member not found." });

                var userId = User.GetUserId();
                if (userId.HasValue)
                {
                    var isAssigned = await _projectService.IsUserAssignedToProjectAsync(existing.ProjectId, userId.Value);
                    if (!isAssigned)
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have access to manage members of this project." });
                    }
                }
            }

            var removed = await _projectMemberService.RemoveMemberAsync(memberId, tenantId.Value);
            if (!removed)
                return NotFound(new { success = false, message = "Project member not found." });

            return NoContent();
        }
    }
}