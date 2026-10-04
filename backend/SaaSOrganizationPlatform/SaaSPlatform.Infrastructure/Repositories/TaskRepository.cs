using Microsoft.EntityFrameworkCore;
using SaaSPlatform.Application.DTOS;
using SaaSPlatform.Application.Interfaces;
using SaaSPlatform.Domain.Entities;
using SaaSPlatform.Infrastructure.Data;
using SaaSPlatform_Model.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaaSPlatform.Infrastructure.Repositories
{
    public class TaskRepository : ITaskRepository
    {
        private readonly ApplicationDbContext _context;
        public TaskRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        // Paged, filtered task list for one tenant. Filtering and paging happen in the database.
        public Task<PagedResult<TaskItem>> GetTasksPage(Guid tenantId, Guid? projectId, string? status, string? search, int page, int pageSize)
            => GetTasksPage(tenantId, projectId, status, search, page, pageSize, null, null);

        public async Task<PagedResult<TaskItem>> GetTasksPage(
            Guid tenantId,
            Guid? projectId,
            string? status,
            string? search,
            int page,
            int pageSize,
            Guid? assignedUserId,
            Guid? memberUserId)
        {
            var query = _context.TaskItems.AsNoTracking()
                // TaskItem carries the tenant key, so this avoids a join through
                // Project and can use the tenant/status index.
                .Where(t => t.TenantId == tenantId && !t.IsDeleted);

            if (memberUserId.HasValue)
            {
                var mid = memberUserId.Value;
                query = query.Where(t =>
                    t.AssignedUserId == mid ||
                    _context.ProjectMembers.Any(pm => pm.ProjectId == t.ProjectId && pm.UserId == mid) ||
                    _context.Projects.Any(p => p.Id == t.ProjectId && p.OwnerId == mid));
            }

            if (assignedUserId.HasValue && assignedUserId.Value != Guid.Empty)
            {
                query = query.Where(t => t.AssignedUserId == assignedUserId.Value);
            }

            if (projectId.HasValue && projectId.Value != Guid.Empty)
            {
                query = query.Where(t => t.ProjectId == projectId.Value);
            }

            if (!string.IsNullOrEmpty(status))
            {
                var lowerStatus = status.ToLower();
                query = query.Where(t => (t.Status ?? string.Empty).ToLower() == lowerStatus);
            }

            if (!string.IsNullOrEmpty(search))
            {
                var lowerSearch = search.ToLower();
                query = query.Where(t =>
                    t.Name.ToLower().Contains(lowerSearch) ||
                    t.Description.ToLower().Contains(lowerSearch));
            }

            var totalCount = await query.CountAsync();

            var tasks = await query
                .Include(t => t.Project)
                .Include(t => t.AssignedUser)
                // Newest first; Id breaks ties so pages never skip or repeat a row.
                .OrderByDescending(t => t.CreatedAt)
                .ThenBy(t => t.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return new PagedResult<TaskItem>
            {
                Data = tasks,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize
            };
        }

        public Task<SaaSPlatform.Application.DTOS.Tasks.TaskSummaryDto> GetTaskSummaryAsync(Guid tenantId, Guid? projectId = null)
            => GetTaskSummaryAsync(tenantId, projectId, null, null);

        public async Task<SaaSPlatform.Application.DTOS.Tasks.TaskSummaryDto> GetTaskSummaryAsync(
            Guid tenantId,
            Guid? projectId,
            Guid? memberUserId,
            Guid? assignedUserId)
        {
            var query = _context.TaskItems.AsNoTracking().Where(t => t.TenantId == tenantId && !t.IsDeleted);

            if (memberUserId.HasValue)
            {
                var mid = memberUserId.Value;
                query = query.Where(t =>
                    t.AssignedUserId == mid ||
                    _context.ProjectMembers.Any(pm => pm.ProjectId == t.ProjectId && pm.UserId == mid) ||
                    _context.Projects.Any(p => p.Id == t.ProjectId && p.OwnerId == mid));
            }

            if (assignedUserId.HasValue && assignedUserId.Value != Guid.Empty)
            {
                query = query.Where(t => t.AssignedUserId == assignedUserId.Value);
            }

            if (projectId.HasValue && projectId.Value != Guid.Empty)
            {
                query = query.Where(t => t.ProjectId == projectId.Value);
            }

            var total = await query.CountAsync();
            var inProgress = await query.CountAsync(t => t.Status == "In Progress");
            var completed = await query.CountAsync(t => t.Status == "Completed" || t.Status == "Done" || t.IsCompleted);
            var todo = total - (inProgress + completed);

            return new SaaSPlatform.Application.DTOS.Tasks.TaskSummaryDto
            {
                Total = total,
                InProgress = inProgress,
                Completed = completed,
                Todo = Math.Max(0, todo)
            };
        }

        public async Task<TaskItem?> GetByIdAsync(Guid Id)
        {
            return await _context.TaskItems.FindAsync(Id);
        }


        public async Task<TaskItem> AddAsync(TaskItem task)
        {
            _context.TaskItems.Add(task);
            await _context.SaveChangesAsync();
            return task;
        }

        public async Task UpdateAsync(TaskItem task)
        {
            _context.Update(task);
            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(TaskItem task)
        {
            _context.TaskItems.Remove(task);
            await _context.SaveChangesAsync();
        }

    }
}