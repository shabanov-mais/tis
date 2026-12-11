using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Mappers;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Implementations;

public class TaskService : ITaskService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public TaskService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<TaskResponseDto> CreateTaskAsync(CreateTaskDto dto, Guid creatorId)
    {
        var assigneeIds = dto.AssigneeIds.Distinct().ToList();
        if (assigneeIds.Count > 0)
            await ValidateDelegationTargetsAsync(creatorId, assigneeIds);

        var task = TaskMapper.ToTaskItem(dto, creatorId);

        if (assigneeIds.Count > 0)
        {
            var assignedAt = DateTime.UtcNow;
            task.Assignments = assigneeIds
                .Select(id => TaskMapper.ToTaskAssignment(id, creatorId, assignedAt))
                .ToList();
        }

        if (dto.Files.Any())
        {
            task.Files = dto.Files
                .Select(f => TaskMapper.ToTaskFile(f))
                .ToList();
        }

        _context.Tasks.Add(task);
        NotificationWriter.Add(
            _context,
            assigneeIds,
            creatorId,
            NotificationType.TaskAssigned,
            "Yeni tapşırıq",
            $"Sizə yeni tapşırıq təyin edildi: {task.Title}",
            "task",
            task.Id);
        await _context.SaveChangesAsync();

        return await LoadTaskResponseDtoAsync(task.Id);
    }

    public async Task<List<TaskResponseDto>> GetMyTasksAsync(Guid userId)
    {
        var taskIds = await _context.Tasks
            .Where(t => t.CreatorId == userId)
            .Select(t => t.Id)
            .ToListAsync();

        var result = new List<TaskResponseDto>();
        foreach (var id in taskIds)
            result.Add(await LoadTaskResponseDtoAsync(id));

        return result;
    }

    public async Task<List<TaskResponseDto>> GetAssignedToMeAsync(Guid userId)
    {
        var taskIds = await _context.TaskAssignments
            .Where(a => a.AssigneeId == userId)
            .Select(a => a.TaskId)
            .Distinct()
            .ToListAsync();

        var result = new List<TaskResponseDto>();
        foreach (var id in taskIds)
            result.Add(await LoadTaskResponseDtoAsync(id));

        return result;
    }

    public async Task<List<TaskResponseDto>> GetAllTasksAsync()
    {
        var taskIds = await _context.Tasks
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => t.Id)
            .ToListAsync();

        var result = new List<TaskResponseDto>();
        foreach (var id in taskIds)
            result.Add(await LoadTaskResponseDtoAsync(id));

        return result;
    }

    public async Task<List<TaskResponseDto>> GetAllTasksForAdminAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !UserRoleValues.TryParse(user.Role, out var userRole) ||
            !UserRoleValues.CanManageUsers(userRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        return await GetAllTasksAsync();
    }

    public async Task<List<TaskResponseDto>> GetTasksInScopeAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        UserRoleValues.TryParse(user.Role, out var userRole);
        if (userRole == UserRole.SuperAdmin)
            return await GetAllTasksAsync();
        if (userRole == UserRole.DepartmentAdmin)
            return await GetTasksScopedAsync(user.DepartmentId, null);
        if (userRole == UserRole.Admin)
            return await GetTasksScopedAsync(null, user.InstitutionId);

        var myTasks = await GetMyTasksAsync(userId);
        var assignedTasks = await GetAssignedToMeAsync(userId);
        var allTasks = myTasks
            .Concat(assignedTasks)
            .GroupBy(task => task.Id)
            .Select(group => group.First())
            .ToList();
        return allTasks;
    }

    public async Task<TaskResponseDto> GetByIdAsync(Guid taskId, Guid requesterId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        bool isCreator = task.CreatorId == requesterId;
        bool isAssignee = task.Assignments.Any(a => a.AssigneeId == requesterId);

        if (!isCreator && !isAssignee)
            throw new UnauthorizedAccessException("Bu tapşırığa giriş icazəniz yoxdur.");

        return await LoadTaskResponseDtoAsync(taskId);
    }

    public async Task<TaskResponseDto> UpdateTaskAsync(Guid taskId, UpdateTaskDto dto, Guid requesterId)
    {
        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        bool isCreator = task.CreatorId == requesterId;
        bool isObserver = await _context.TaskAssignments
            .AnyAsync(a => a.TaskId == taskId && a.AssigneeId == requesterId && a.IsObserver);

        if (!isCreator && !isObserver)
            throw new UnauthorizedAccessException("Yalnız yaradıcı və ya nəzarətçi redaktə edə bilər.");

        TaskMapper.ApplyUpdate(task, dto);

        var existingAssignments = await _context.TaskAssignments
            .Where(a => a.TaskId == taskId).ToListAsync();

        var existingMap = existingAssignments.ToDictionary(a => a.AssigneeId);
        var newIds = dto.Assignees.Select(a => a.Id).ToHashSet();
        var newAssigneeIds = dto.Assignees
            .Where(a => !existingMap.ContainsKey(a.Id))
            .Select(a => a.Id)
            .Distinct()
            .ToList();

        if (newAssigneeIds.Count > 0)
            await ValidateDelegationTargetsAsync(requesterId, newAssigneeIds);

        if (newAssigneeIds.Count > 0 && task.CompletionApprovalStatus == TaskCompletionApprovalStatus.Approved)
        {
            ResetTaskCompletionApproval(task);
            ReopenCompletedAssignments(existingAssignments);
        }

        var assignedAt = DateTime.UtcNow;

        // Remove assignees no longer in the list
        _context.TaskAssignments.RemoveRange(
            existingAssignments.Where(a => !newIds.Contains(a.AssigneeId)));

        foreach (var item in dto.Assignees)
        {
            // Məlumat xarakterli təyinat nəzarətçiliklə birləşə bilməz
            bool isInformational = item.IsInformational;
            bool assigneeIsObserver = !isInformational && item.IsObserver;

            if (existingMap.TryGetValue(item.Id, out var existing))
            {
                // Update observer/informational flags, preserve status
                existing.IsObserver = assigneeIsObserver;
                existing.IsInformational = isInformational;

                // Məlumat xarakterlidirsə icra statusu saxlanmır
                if (isInformational) existing.Status = TaskItemStatus.Pending;

                // Rol məlumatdan çıxarılıbsa qəbul qeydi də silinir
                if (!isInformational)
                {
                    existing.IsInfoAcknowledged = false;
                    existing.InfoAcknowledgedAt = null;
                }
            }
            else
            {
                // New assignee
                _context.TaskAssignments.Add(
                    TaskMapper.ToTaskAssignment(item, taskId, requesterId, assignedAt));
            }
        }

        var existingFiles = await _context.TaskFiles
            .Where(f => f.TaskId == taskId).ToListAsync();
        _context.TaskFiles.RemoveRange(existingFiles);
        if (dto.Files.Any())
        {
            _context.TaskFiles.AddRange(dto.Files.Select(f => TaskMapper.ToTaskFile(f, taskId)));
        }

        NotificationWriter.Add(
            _context,
            newAssigneeIds,
            requesterId,
            NotificationType.TaskAssigned,
            "Yeni tapşırıq",
            $"Sizə tapşırıq təyin edildi: {task.Title}",
            "task",
            task.Id);
        await _context.SaveChangesAsync();
        return await LoadTaskResponseDtoAsync(taskId);
    }

    public async Task<TaskResponseDto> DelegateTaskAsync(Guid taskId, List<Guid> assigneeIds, Guid requesterId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        bool canDelegate = task.CreatorId == requesterId ||
            task.Assignments.Any(a => a.AssigneeId == requesterId && !a.IsInformational);
        if (!canDelegate)
            throw new UnauthorizedAccessException("Yalnız tapşırıq yaradıcısı və ya icraçısı tapşırığı yönləndirə bilər.");

        var existingAssigneeIds = task.Assignments.Select(a => a.AssigneeId).ToHashSet();
        var newAssigneeIds = assigneeIds
            .Distinct()
            .Where(id => !existingAssigneeIds.Contains(id))
            .ToList();
        if (newAssigneeIds.Count == 0)
            throw new ArgumentException("Yeni icraçı seçilməyib.");

        await ValidateDelegationTargetsAsync(requesterId, newAssigneeIds);

        if (task.CompletionApprovalStatus == TaskCompletionApprovalStatus.Approved)
        {
            ResetTaskCompletionApproval(task);
            ReopenCompletedAssignments(task.Assignments);
        }

        var assignedAt = DateTime.UtcNow;
        _context.TaskAssignments.AddRange(newAssigneeIds.Select(id =>
            TaskMapper.ToTaskAssignment(id, requesterId, assignedAt, taskId)));
        NotificationWriter.Add(
            _context,
            newAssigneeIds,
            requesterId,
            NotificationType.TaskAssigned,
            "Yeni tapşırıq",
            $"Sizə tapşırıq yönləndirildi: {task.Title}",
            "task",
            taskId);

        await _context.SaveChangesAsync();
        return await LoadTaskResponseDtoAsync(taskId);
    }

    private async Task ValidateDelegationTargetsAsync(Guid assignerId, IReadOnlyCollection<Guid> targetIds)
    {
        var assigner = await _context.Users.FirstOrDefaultAsync(u => u.Id == assignerId)
            ?? throw new KeyNotFoundException("Tapşırığı yönləndirən istifadəçi tapılmadı.");
        var targets = await _context.Users
            .Where(u => targetIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);
        if (targets.Count != targetIds.Distinct().Count())
            throw new KeyNotFoundException("Təyin edilən istifadəçilərdən biri tapılmadı.");

        foreach (var targetId in targetIds.Distinct())
        {
            if (!await CanDelegateTo(assigner, targets[targetId]))
                throw new UnauthorizedAccessException(
                    $"Bu tapşırığı {targets[targetId].FullName} istifadəçisinə yönləndirmək icazəniz yoxdur.");
        }
    }

    private async Task<bool> CanDelegateTo(AppUser assigner, AppUser target)
    {
        if (assigner.Id == target.Id || UserRoleValues.Is(assigner.Role, UserRole.SuperAdmin))
            return true;

        var assignerRoleRank = UserRoleValues.AdministrativeRank(assigner.Role);
        var targetRoleRank = UserRoleValues.AdministrativeRank(target.Role);
        if (assignerRoleRank > targetRoleRank)
        {
            if (UserRoleValues.Is(assigner.Role, UserRole.Admin))
                return assigner.InstitutionId.HasValue && assigner.InstitutionId == target.InstitutionId;

            if (UserRoleValues.Is(assigner.Role, UserRole.DepartmentAdmin))
                return IsSameDepartment(assigner, target);
        }

        // Ordinary employees cannot reassign tasks based only on rank.
        // Delegation authority belongs to institution/department administrators.
        return false;
    }

    private static bool IsSameDepartment(AppUser first, AppUser second) =>
        first.InstitutionId.HasValue &&
        first.InstitutionId == second.InstitutionId &&
        first.DepartmentId.HasValue &&
        first.DepartmentId == second.DepartmentId;

    public async Task UpdateStatusAsync(Guid taskId, Guid userId, TaskItemStatus status)
    {
        var assignment = await _context.TaskAssignments
            .FirstOrDefaultAsync(a => a.TaskId == taskId && a.AssigneeId == userId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı və ya sizə verilməyib.");

        if (assignment.IsInformational)
            throw new UnauthorizedAccessException(
                "Bu tapşırıq sizə yalnız məlumat üçün göndərilib, icra statusu dəyişə bilməzsiniz.");

        if (assignment.Status != status)
        {
            assignment.StatusChangedAt = DateTime.UtcNow;
            var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
                ?? throw new KeyNotFoundException("Tapşırıq tapılmadı.");
            NotificationWriter.Add(
                _context,
                [task.CreatorId],
                userId,
                NotificationType.TaskStatus,
                "Tapşırıq statusu dəyişdi",
                $"{task.Title}: {status}",
                "task",
                taskId);
        }

        assignment.Status = status;
        await _context.SaveChangesAsync();
    }

    public async Task AcknowledgeInfoAsync(Guid taskId, Guid userId)
    {
        var assignment = await _context.TaskAssignments
            .FirstOrDefaultAsync(a => a.TaskId == taskId && a.AssigneeId == userId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı və ya sizə verilməyib.");

        if (!assignment.IsInformational)
            throw new UnauthorizedAccessException(
                "Bu tapşırıq sizə məlumat xarakterli göndərilməyib.");

        if (assignment.IsInfoAcknowledged) return;

        assignment.IsInfoAcknowledged = true;
        assignment.InfoAcknowledgedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }

    public async Task CompleteTaskAsync(Guid taskId, Guid requesterId, bool value = true)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız yaradıcı tamamlaya bilər.");
        if (value && task.Assignments.Any(a => !a.IsInformational))
            throw new InvalidOperationException("İcraçı tamamlanmanı təsdiqə göndərməlidir; tapşırıq yalnız rəhbər təsdiqindən sonra tamamlanır.");

        var changed = task.IsCompleted != value;
        task.IsCompleted = value;
        task.CompletedAt = value ? DateTime.UtcNow : null;
        if (value)
        {
            task.CompletionApprovalStatus = TaskCompletionApprovalStatus.Approved;
            task.CompletionSubmittedById = requesterId;
            task.CompletionSubmittedAt = task.CompletedAt;
            task.CompletionReviewedById = requesterId;
            task.CompletionReviewedAt = task.CompletedAt;
        }
        else
        {
            if (task.CompletionApprovalStatus != TaskCompletionApprovalStatus.NotSubmitted)
                ResetTaskCompletionApproval(task);
            ReopenCompletedAssignments(task.Assignments);
        }
        if (changed && value)
        {
            NotificationWriter.Add(
                _context,
                task.Assignments.Select(a => a.AssigneeId),
                requesterId,
                NotificationType.TaskStatus,
                "Tapşırıq tamamlandı",
                $"Tapşırıq tamamlandı: {task.Title}",
                "task",
                taskId);
        }
        await _context.SaveChangesAsync();
    }

    public async Task<TaskResponseDto> SubmitTaskCompletionAsync(Guid taskId, Guid requesterId)
    {
        var task = await _context.Tasks.Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı.");
        if (!task.Assignments.Any(a => a.AssigneeId == requesterId && !a.IsInformational))
            throw new UnauthorizedAccessException("Tapşırığı yalnız təyin olunmuş icraçı təsdiqə göndərə bilər.");
        if (task.CompletionApprovalStatus == TaskCompletionApprovalStatus.AwaitingApproval ||
            (task.CompletionApprovalStatus == TaskCompletionApprovalStatus.Approved && task.IsCompleted))
            throw new InvalidOperationException("Tapşırıq artıq təsdiq gözləyir və ya təsdiqlənib.");

        if (task.CompletionApprovalStatus == TaskCompletionApprovalStatus.Approved)
            ResetTaskCompletionApproval(task);

        task.CompletionApprovalStatus = TaskCompletionApprovalStatus.AwaitingApproval;
        task.CompletionSubmittedById = requesterId;
        task.CompletionSubmittedAt = DateTime.UtcNow;
        task.CompletionReviewedById = null;
        task.CompletionReviewedAt = null;
        NotificationWriter.Add(_context, [task.CreatorId], requesterId,
            NotificationType.TaskCompletionApprovalRequested, "Tapşırıq təsdiq gözləyir",
            $"İcraçı tapşırığın tamamlanmasını təsdiqə göndərdi: {task.Title}", "task", taskId);
        await _context.SaveChangesAsync();
        return await LoadTaskResponseDtoAsync(taskId);
    }

    public async Task<TaskResponseDto> ReviewTaskCompletionAsync(Guid taskId, Guid requesterId, bool approve)
    {
        var task = await _context.Tasks.Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı.");
        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Tapşırığı yalnız yaradan təsdiqləyə və ya geri qaytara bilər.");
        if (task.CompletionApprovalStatus != TaskCompletionApprovalStatus.AwaitingApproval)
            throw new InvalidOperationException("Yalnız təsdiq gözləyən tapşırığa baxıla bilər.");

        task.CompletionReviewedById = requesterId;
        task.CompletionReviewedAt = DateTime.UtcNow;
        task.CompletionApprovalStatus = approve ? TaskCompletionApprovalStatus.Approved : TaskCompletionApprovalStatus.Returned;
        task.IsCompleted = approve;
        task.CompletedAt = approve ? DateTime.UtcNow : null;
        var recipientIds = task.CompletionSubmittedById.HasValue
            ? new[] { task.CompletionSubmittedById.Value }
            : task.Assignments.Where(a => !a.IsInformational).Select(a => a.AssigneeId);
        NotificationWriter.Add(_context, recipientIds, requesterId,
            approve ? NotificationType.TaskCompletionApproved : NotificationType.TaskCompletionReturned,
            approve ? "Tapşırıq təsdiqləndi" : "Tapşırıq düzəliş üçün qaytarıldı",
            approve ? $"Rəhbər tapşırığı təsdiqlədi: {task.Title}" : $"Rəhbər tapşırığı düzəliş üçün qaytardı: {task.Title}",
            "task", taskId);
        await _context.SaveChangesAsync();
        return await LoadTaskResponseDtoAsync(taskId);
    }

    private static void ResetTaskCompletionApproval(TaskItem task)
    {
        task.IsCompleted = false;
        task.CompletedAt = null;
        task.CompletionApprovalStatus = TaskCompletionApprovalStatus.NotSubmitted;
        task.CompletionSubmittedById = null;
        task.CompletionSubmittedAt = null;
        task.CompletionReviewedById = null;
        task.CompletionReviewedAt = null;
    }

    private static void ReopenCompletedAssignments(IEnumerable<TaskAssignment> assignments)
    {
        var reopenedAt = DateTime.UtcNow;
        foreach (var assignment in assignments.Where(a => a.Status == TaskItemStatus.Completed))
        {
            assignment.Status = TaskItemStatus.InProgress;
            assignment.StatusChangedAt = reopenedAt;
        }
    }

    public async Task<CommentDto> AddCommentAsync(Guid taskId, Guid authorId, AddCommentDto dto)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        bool isCreator = task.CreatorId == authorId;
        bool isAssignee = task.Assignments.Any(a => a.AssigneeId == authorId);

        if (!isCreator && !isAssignee)
            throw new UnauthorizedAccessException("Bu tapşırığa giriş icazəniz yoxdur.");

        if (dto.FileName is not null &&
            (dto.FileSize <= 0 || dto.FileSize > 5 * 1024 * 1024 ||
             string.IsNullOrWhiteSpace(dto.ContentType) ||
             string.IsNullOrWhiteSpace(dto.Base64Data)))
            throw new ArgumentException("Fayl məlumatları yanlışdır və ya fayl 5MB limitini keçir.");

        var author = await _context.Users.FindAsync(authorId)
            ?? throw new KeyNotFoundException("İstifadəçi tapılmadı.");

        TaskComment? repliedComment = null;
        if (dto.ReplyToCommentId.HasValue)
        {
            repliedComment = await _context.TaskComments
                .Include(c => c.Author)
                .FirstOrDefaultAsync(c =>
                    c.Id == dto.ReplyToCommentId.Value &&
                    c.TaskId == taskId);
            if (repliedComment is null)
                throw new ArgumentException("Cavab verilən mesaj bu tapşırıqda tapılmadı.");
            if (repliedComment.IsDeleted)
                throw new ArgumentException("Silinmiş mesaja cavab vermək mümkün deyil.");
        }

        var comment = TaskMapper.ToComment(dto, taskId, authorId, repliedComment);

        _context.TaskComments.Add(comment);
        NotificationWriter.Add(
            _context,
            task.Assignments.Select(a => a.AssigneeId).Append(task.CreatorId),
            authorId,
            NotificationType.TaskComment,
            "Tapşırığa yeni şərh",
            $"{author.FullName} şərh yazdı: {task.Title}",
            "task",
            taskId);

        // Mesaj göndərən xaricindəki bütün iştirakçıların oxunmamış bildirişini yandır
        foreach (var a in task.Assignments.Where(a => a.AssigneeId != authorId))
            a.IsSeen = false;

        // Creator başqası tərəfindən mesaj göndərilərsə creator-a da bildiriş
        if (task.CreatorId != authorId)
            task.CreatorHasNewMessage = true;

        await _context.SaveChangesAsync();

        return TaskMapper.ToCommentDto(comment, author);
    }

    public async Task DeleteCommentAsync(Guid taskId, Guid commentId, Guid requesterId)
    {
        var comment = await _context.TaskComments
            .FirstOrDefaultAsync(c => c.Id == commentId && c.TaskId == taskId)
            ?? throw new KeyNotFoundException("Mesaj tapılmadı.");

        if (comment.AuthorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız mesajın müəllifi onu silə bilər.");

        if (comment.IsDeleted)
            return;

        comment.IsDeleted = true;
        comment.DeletedAt = DateTime.UtcNow;
        comment.Text = string.Empty;
        comment.FileName = null;
        comment.FileSize = 0;
        comment.ContentType = null;
        comment.Base64Data = null;

        await _context.SaveChangesAsync();
    }

    public async Task<List<TaskResponseDto>> GetTasksScopedAsync(Guid? departmentId, Guid? institutionId)
    {
        List<Guid> userIds;
        if (departmentId.HasValue)
            userIds = await _context.Users.Where(u => u.DepartmentId == departmentId).Select(u => u.Id).ToListAsync();
        else if (institutionId.HasValue)
            userIds = await _context.Users.Where(u => u.InstitutionId == institutionId).Select(u => u.Id).ToListAsync();
        else
            return [];

        var taskIds = await _context.Tasks
            .Where(t => userIds.Contains(t.CreatorId) || t.Assignments.Any(a => userIds.Contains(a.AssigneeId)))
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => t.Id)
            .Distinct()
            .ToListAsync();

        var result = new List<TaskResponseDto>();
        foreach (var id in taskIds)
            result.Add(await LoadTaskResponseDtoAsync(id));
        return result;
    }

    public async Task DeleteAsync(Guid taskId, Guid requesterId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .Include(t => t.SubTasks)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız yaradıcı silə bilər.");

        _context.TaskAssignments.RemoveRange(task.Assignments);
        _context.SubTasks.RemoveRange(task.SubTasks);
        _context.Tasks.Remove(task);
        await _context.SaveChangesAsync();
    }

    public async Task MarkAsReadAsync(Guid taskId, Guid userId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        var assignment = task.Assignments.FirstOrDefault(a => a.AssigneeId == userId);
        if (task.CreatorId != userId && assignment is null)
            throw new UnauthorizedAccessException("Bu tapşırığa giriş icazəniz yoxdur.");

        if (assignment != null && !assignment.IsSeen)
            assignment.IsSeen = true;

        if (task.CreatorId == userId && task.CreatorHasNewMessage)
            task.CreatorHasNewMessage = false;

        var commentIds = await _context.TaskComments
            .Where(c => c.TaskId == taskId && !c.IsDeleted)
            .Select(c => c.Id)
            .ToListAsync();
        var alreadyReadIds = await _context.TaskCommentReads
            .Where(r => r.UserId == userId && commentIds.Contains(r.CommentId))
            .Select(r => r.CommentId)
            .ToListAsync();
        var alreadyReadIdSet = alreadyReadIds.ToHashSet();
        var newlyRead = commentIds
            .Where(commentId => !alreadyReadIdSet.Contains(commentId))
            .Select(commentId => TaskMapper.ToTaskCommentRead(commentId, userId, DateTime.UtcNow));
        _context.TaskCommentReads.AddRange(newlyRead);

        await _context.SaveChangesAsync();
    }

    public async Task<SubTaskDto> AddSubTaskAsync(Guid taskId, Guid requesterId, string title)
    {
        var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız yaradıcı alt tapşırıq əlavə edə bilər.");

        var subTask = TaskMapper.ToSubTask(taskId, title);
        _context.SubTasks.Add(subTask);
        await _context.SaveChangesAsync();

        return TaskMapper.ToSubTaskDto(subTask);
    }

    public async Task<SubTaskDto> UpdateSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, string title)
    {
        var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız alt tapşırığı yaradan şəxs title-ni dəyişə bilər.");

        var subTask = await _context.SubTasks.FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");

        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Alt tapşırıq title-i boş ola bilməz.");

        subTask.Title = title.Trim();
        await _context.SaveChangesAsync();

        return TaskMapper.ToSubTaskDto(subTask);
    }

    public async Task<SubTaskDto> AssignSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, List<Guid> assigneeIds)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız tapşırıq yaradıcısı alt tapşırıq icraçısını təyin edə bilər.");

        var subTask = await _context.SubTasks
            .Include(s => s.Assignee)
            .Include(s => s.AssigneeAssignments)
            .FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");

        var selectedIds = assigneeIds.Distinct().ToList();
        var newAssigneeIds = selectedIds
            .Except(subTask.AssigneeAssignments.Select(a => a.AssigneeId))
            .ToList();
        var eligibleIds = task.Assignments
            .Where(a => !a.IsInformational)
            .Select(a => a.AssigneeId)
            .ToHashSet();
        if (selectedIds.Any(id => !eligibleIds.Contains(id)))
            throw new UnauthorizedAccessException("İcraçı əsas tapşırığın təyinatlı icraçılarından olmalıdır.");

        _context.Set<SubTaskAssignment>().RemoveRange(subTask.AssigneeAssignments);
        subTask.AssigneeAssignments = selectedIds
            .Select(id => TaskMapper.ToSubTaskAssignment(subTaskId, id))
            .ToList();
        subTask.AssigneeId = selectedIds.Count > 0 ? selectedIds[0] : null;
        NotificationWriter.Add(
            _context,
            newAssigneeIds,
            requesterId,
            NotificationType.SubtaskAssigned,
            "Alt tapşırıq təyin edildi",
            $"Sizə alt tapşırıq təyin edildi: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();
        await _context.Entry(subTask).Reference(s => s.Assignee).LoadAsync();

        var assignees = await _context.Users
            .Where(u => selectedIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);
        var assigneeDtos = selectedIds
            .Where(assignees.ContainsKey)
            .Select(id => TaskMapper.ToSubTaskAssigneeDto(id, assignees[id]))
            .ToList();

        return TaskMapper.ToSubTaskDto(subTask, assigneeDtos);
    }

    public async Task<SubTaskDto> SubmitSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        var subTask = await _context.SubTasks
            .Include(s => s.Assignee)
            .Include(s => s.AssigneeAssignments)
                .ThenInclude(a => a.Assignee)
            .Include(s => s.CompletedBy)
            .FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");

        bool isAssignedExecutor = subTask.AssigneeAssignments.Any(a => a.AssigneeId == requesterId) &&
            task.Assignments.Any(a => a.AssigneeId == requesterId && !a.IsInformational);
        if (!isAssignedExecutor)
            throw new UnauthorizedAccessException("Alt tapşırığı yalnız təyin olunmuş icraçı təsdiqə göndərə bilər.");
        if (subTask.ApprovalStatus is SubTaskApprovalStatus.AwaitingApproval or SubTaskApprovalStatus.Approved)
            throw new InvalidOperationException("Alt tapşırıq artıq təsdiq gözləyir və ya təsdiqlənib.");

        subTask.ApprovalStatus = SubTaskApprovalStatus.AwaitingApproval;
        subTask.SubmittedById = requesterId;
        subTask.SubmittedAt = DateTime.UtcNow;
        subTask.ReviewedById = null;
        subTask.ReviewedAt = null;
        var reviewerId = GetSubTaskReviewerId(task);
        NotificationWriter.Add(
            _context,
            [reviewerId],
            requesterId,
            NotificationType.SubtaskApprovalRequested,
            "Alt tapşırıq təsdiq gözləyir",
            $"İcraçı alt tapşırığın tamamlanmasını təsdiqə göndərdi: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();

        return TaskMapper.ToSubTaskDto(subTask, reviewerId);
    }

    public async Task<SubTaskDto> ReviewSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, bool approve)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        var subTask = await _context.SubTasks
            .Include(s => s.Assignee)
            .Include(s => s.AssigneeAssignments)
                .ThenInclude(a => a.Assignee)
            .FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");
        if (subTask.ApprovalStatus != SubTaskApprovalStatus.AwaitingApproval)
            throw new InvalidOperationException("Yalnız təsdiq gözləyən alt tapşırığa baxıla bilər.");

        var reviewerId = GetSubTaskReviewerId(task);
        if (reviewerId != requesterId)
            throw new UnauthorizedAccessException("Alt tapşırığı yalnız icraçının birbaşa rəhbəri təsdiqləyə və ya geri qaytara bilər.");

        subTask.ReviewedById = requesterId;
        subTask.ReviewedAt = DateTime.UtcNow;
        if (approve)
        {
            subTask.ApprovalStatus = SubTaskApprovalStatus.Approved;
            subTask.IsCompleted = true;
            subTask.CompletedById = subTask.SubmittedById;
        }
        else
        {
            subTask.ApprovalStatus = SubTaskApprovalStatus.Returned;
            subTask.IsCompleted = false;
            subTask.CompletedById = null;
        }

        IEnumerable<Guid> recipients = subTask.SubmittedById.HasValue
            ? new[] { subTask.SubmittedById.Value }
            : subTask.AssigneeAssignments.Select(a => a.AssigneeId);
        NotificationWriter.Add(
            _context,
            recipients,
            requesterId,
            approve ? NotificationType.SubtaskApproved : NotificationType.SubtaskReturned,
            approve ? "Alt tapşırıq təsdiqləndi" : "Alt tapşırıq düzəliş üçün qaytarıldı",
            approve
                ? $"Rəhbər alt tapşırığı təsdiqlədi: {subTask.Title}"
                : $"Rəhbər alt tapşırığı düzəliş üçün geri qaytardı: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();
        await _context.Entry(subTask).Reference(s => s.CompletedBy).LoadAsync();

        return TaskMapper.ToSubTaskDto(subTask, reviewerId);
    }

    private static Guid GetSubTaskReviewerId(TaskItem task) => task.CreatorId;

    public async Task<SubTaskDto> WithdrawSubTaskSubmissionAsync(Guid taskId, Guid subTaskId, Guid requesterId)
    {
        var task = await _context.Tasks
            .Include(t => t.Assignments)
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        var subTask = await _context.SubTasks
            .Include(s => s.Assignee)
            .Include(s => s.AssigneeAssignments)
                .ThenInclude(a => a.Assignee)
            .Include(s => s.CompletedBy)
            .FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");

        bool isAssignedExecutor = subTask.AssigneeAssignments.Any(a => a.AssigneeId == requesterId) &&
            task.Assignments.Any(a => a.AssigneeId == requesterId && !a.IsInformational);
        if (!isAssignedExecutor || subTask.SubmittedById != requesterId)
            throw new UnauthorizedAccessException("Təsdiqi yalnız onu göndərmiş icraçı geri götürə bilər.");
        if (subTask.ApprovalStatus != SubTaskApprovalStatus.AwaitingApproval)
            throw new InvalidOperationException("Yalnız rəhbər tərəfindən baxılmamış təsdiq geri götürülə bilər.");

        subTask.ApprovalStatus = SubTaskApprovalStatus.NotSubmitted;
        subTask.SubmittedById = null;
        subTask.SubmittedAt = null;
        subTask.ReviewedById = null;
        subTask.ReviewedAt = null;
        subTask.IsCompleted = false;
        subTask.CompletedById = null;

        NotificationWriter.Add(
            _context,
            [task.CreatorId],
            requesterId,
            NotificationType.SubtaskSubmissionWithdrawn,
            "Alt tapşırıq təsdiqi geri götürüldü",
            $"İcraçı alt tapşırığın təsdiqə göndərilməsini geri götürdü: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();

        return TaskMapper.ToSubTaskDto(subTask);
    }

    public async Task DeleteSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId)
    {
        var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız yaradıcı alt tapşırığı silə bilər.");

        var subTask = await _context.SubTasks.FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");

        _context.SubTasks.Remove(subTask);
        await _context.SaveChangesAsync();
    }

    private async Task<TaskResponseDto> LoadTaskResponseDtoAsync(Guid taskId)
    {
        var task = await _context.Tasks
            .Include(t => t.Creator)
            .Include(t => t.Assignments)
                .ThenInclude(a => a.Assignee)
            .Include(t => t.Comments)
                .ThenInclude(c => c.Author)
            .Include(t => t.Comments)
                .ThenInclude(c => c.ReadReceipts)
                    .ThenInclude(r => r.User)
            .Include(t => t.Files)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.Assignee)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.AssigneeAssignments)
                    .ThenInclude(a => a.Assignee)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.CompletedBy)
            .FirstAsync(t => t.Id == taskId);

        var currentAssignments = task.Assignments
            .Where(a => !a.IsInformational)
            .ToList();
        var latestActiveAssignee = currentAssignments
            .Where(a => a.Status == TaskItemStatus.InProgress)
            .OrderByDescending(a => a.StatusChangedAt ?? a.AssignedAt)
            .ThenByDescending(a => a.AssignedAt)
            .ThenByDescending(a => a.AssigneeId)
            .FirstOrDefault();
        if (latestActiveAssignee is not null)
        {
            currentAssignments = [latestActiveAssignee];
        }
        else if (currentAssignments.Count > 0)
        {
            var latestAssignedAt = currentAssignments.Max(a => a.AssignedAt);
            currentAssignments = currentAssignments
                .Where(a => a.AssignedAt == latestAssignedAt)
                .ToList();
        }

        var routingActorIds = task.Assignments
            .Select(a => a.DelegatedById ?? task.CreatorId)
            .Where(id => id != task.CreatorId)
            .Distinct()
            .ToList();
        var routingActors = await _context.Users
            .Where(u => routingActorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);
        var canonicalRanks = (await _context.UserRanks
                .AsNoTracking()
                .ToListAsync())
            .ToDictionary(rank => rank.Name.Trim(), rank => rank.Name, StringComparer.OrdinalIgnoreCase);

        AppUser? GetRoutingActor(Guid userId) =>
            userId == task.CreatorId
                ? task.Creator
                : routingActors.TryGetValue(userId, out var actor) ? actor : null;

        string? GetCanonicalRank(AppUser? user) =>
            user?.Rank is { } rankName && canonicalRanks.TryGetValue(rankName.Trim(), out var canonicalRank)
                ? canonicalRank
                : null;

        return TaskMapper.ToDto(task, currentAssignments, GetCanonicalRank, GetRoutingActor);
    }

}
