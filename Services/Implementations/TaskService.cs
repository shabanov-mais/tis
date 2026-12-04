using Microsoft.EntityFrameworkCore;
using TaskApi.Data;

public class TaskService : ITaskService
{
    private readonly AppDbContext _context;

    public TaskService(AppDbContext context) => _context = context;

    public async Task<TaskResponseDto> CreateTaskAsync(CreateTaskDto dto, Guid creatorId)
    {
        var task = new TaskItem
        {
            Title = dto.Title,
            Description = dto.Description,
            Priority = dto.Priority,
            Deadline = dto.Deadline,
            Note = dto.Note,
            CreatorId = creatorId
        };

        if (dto.AssigneeIds.Any())
        {
            task.Assignments = dto.AssigneeIds.Select(id => new TaskAssignment
            {
                AssigneeId = id
            }).ToList();
        }

        if (dto.Files.Any())
        {
            task.Files = dto.Files.Select(f => new TaskFile
            {
                FileName = f.FileName,
                FileSize = f.FileSize,
                ContentType = f.ContentType,
                Base64Data = f.Base64Data
            }).ToList();
        }

        _context.Tasks.Add(task);
        NotificationWriter.Add(
            _context,
            dto.AssigneeIds,
            creatorId,
            "task_assigned",
            "Yeni tapşırıq",
            $"Sizə yeni tapşırıq təyin edildi: {task.Title}",
            "task",
            task.Id);
        await _context.SaveChangesAsync();

        return await MapToResponseDto(task.Id);
    }

    public async Task<List<TaskResponseDto>> GetMyTasksAsync(Guid userId)
    {
        var taskIds = await _context.Tasks
            .Where(t => t.CreatorId == userId)
            .Select(t => t.Id)
            .ToListAsync();

        var result = new List<TaskResponseDto>();
        foreach (var id in taskIds)
            result.Add(await MapToResponseDto(id));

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
            result.Add(await MapToResponseDto(id));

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
            result.Add(await MapToResponseDto(id));

        return result;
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

        return await MapToResponseDto(taskId);
    }

    public async Task<TaskResponseDto> UpdateTaskAsync(Guid taskId, UpdateTaskDto dto, Guid requesterId)
    {
        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        bool isCreator = task.CreatorId == requesterId;
        bool isNezaretci = await _context.TaskAssignments
            .AnyAsync(a => a.TaskId == taskId && a.AssigneeId == requesterId && a.IsNezaretci);

        if (!isCreator && !isNezaretci)
            throw new UnauthorizedAccessException("Yalnız yaradıcı və ya nəzarətçi redaktə edə bilər.");

        task.Title = dto.Title;
        task.Note = dto.Note;
        task.Deadline = dto.Deadline;
        if (dto.Priority.HasValue) task.Priority = (Priority)dto.Priority.Value;

        var existingAssignments = await _context.TaskAssignments
            .Where(a => a.TaskId == taskId).ToListAsync();

        var existingMap = existingAssignments.ToDictionary(a => a.AssigneeId);
        var newIds = dto.Assignees.Select(a => a.Id).ToHashSet();
        var newAssigneeIds = dto.Assignees
            .Where(a => !existingMap.ContainsKey(a.Id))
            .Select(a => a.Id)
            .Distinct()
            .ToList();

        // Remove assignees no longer in the list
        _context.TaskAssignments.RemoveRange(
            existingAssignments.Where(a => !newIds.Contains(a.AssigneeId)));

        foreach (var item in dto.Assignees)
        {
            // Məlumat xarakterli təyinat nəzarətçiliklə birləşə bilməz
            bool isMelumat = item.IsMelumat;
            bool isNez = !isMelumat && item.IsNezaretci;

            if (existingMap.TryGetValue(item.Id, out var existing))
            {
                // Update nezaretci/melumat flags, preserve status
                existing.IsNezaretci = isNez;
                existing.IsMelumat = isMelumat;

                // Məlumat xarakterlidirsə icra statusu saxlanmır
                if (isMelumat) existing.Status = TaskItemStatus.Pending;

                // Rol məlumatdan çıxarılıbsa qəbul qeydi də silinir
                if (!isMelumat)
                {
                    existing.MelumatQebul = false;
                    existing.MelumatQebulTarixi = null;
                }
            }
            else
            {
                // New assignee
                _context.TaskAssignments.Add(new TaskAssignment
                {
                    AssigneeId = item.Id,
                    TaskId = taskId,
                    IsNezaretci = isNez,
                    IsMelumat = isMelumat
                });
            }
        }

        var existingFiles = await _context.TaskFiles
            .Where(f => f.TaskId == taskId).ToListAsync();
        _context.TaskFiles.RemoveRange(existingFiles);
        if (dto.Files.Any())
        {
            _context.TaskFiles.AddRange(dto.Files.Select(f => new TaskFile
            {
                FileName = f.FileName,
                FileSize = f.FileSize,
                ContentType = f.ContentType,
                Base64Data = f.Base64Data,
                TaskId = taskId
            }));
        }

        NotificationWriter.Add(
            _context,
            newAssigneeIds,
            requesterId,
            "task_assigned",
            "Yeni tapşırıq",
            $"Sizə tapşırıq təyin edildi: {task.Title}",
            "task",
            task.Id);
        await _context.SaveChangesAsync();
        return await MapToResponseDto(taskId);
    }

    public async Task UpdateStatusAsync(Guid taskId, Guid userId, TaskItemStatus status)
    {
        var assignment = await _context.TaskAssignments
            .FirstOrDefaultAsync(a => a.TaskId == taskId && a.AssigneeId == userId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı və ya sizə verilməyib.");

        if (assignment.IsMelumat)
            throw new UnauthorizedAccessException(
                "Bu tapşırıq sizə yalnız məlumat üçün göndərilib, icra statusu dəyişə bilməzsiniz.");

        if (assignment.Status != status)
        {
            var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
                ?? throw new KeyNotFoundException("Tapşırıq tapılmadı.");
            NotificationWriter.Add(
                _context,
                [task.CreatorId],
                userId,
                "task_status",
                "Tapşırıq statusu dəyişdi",
                $"{task.Title}: {status}",
                "task",
                taskId);
        }

        assignment.Status = status;
        await _context.SaveChangesAsync();
    }

    public async Task AcceptMelumatAsync(Guid taskId, Guid userId)
    {
        var assignment = await _context.TaskAssignments
            .FirstOrDefaultAsync(a => a.TaskId == taskId && a.AssigneeId == userId)
            ?? throw new KeyNotFoundException("Tapşırıq tapılmadı və ya sizə verilməyib.");

        if (!assignment.IsMelumat)
            throw new UnauthorizedAccessException(
                "Bu tapşırıq sizə məlumat xarakterli göndərilməyib.");

        if (assignment.MelumatQebul) return;

        assignment.MelumatQebul = true;
        assignment.MelumatQebulTarixi = DateTime.UtcNow;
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

        var changed = task.IsCompleted != value;
        task.IsCompleted = value;
        task.CompletedAt = value ? DateTime.UtcNow : null;
        if (changed && value)
        {
            NotificationWriter.Add(
                _context,
                task.Assignments.Select(a => a.AssigneeId),
                requesterId,
                "task_status",
                "Tapşırıq tamamlandı",
                $"Tapşırıq tamamlandı: {task.Title}",
                "task",
                taskId);
        }
        await _context.SaveChangesAsync();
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

        var comment = new TaskComment
        {
            TaskId = taskId,
            AuthorId = authorId,
            Text = dto.Text,
            FileName = dto.FileName,
            FileSize = dto.FileSize,
            ContentType = dto.ContentType,
            Base64Data = dto.Base64Data
        };

        _context.TaskComments.Add(comment);
        NotificationWriter.Add(
            _context,
            task.Assignments.Select(a => a.AssigneeId).Append(task.CreatorId),
            authorId,
            "task_comment",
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

        return new CommentDto
        {
            Id = comment.Id,
            AuthorName = author.FullName,
            AuthorLogin = author.UserName ?? string.Empty,
            Text = comment.Text,
            FileName = comment.FileName,
            FileSize = comment.FileSize,
            ContentType = comment.ContentType,
            Base64Data = comment.Base64Data,
            CreatedAt = comment.CreatedAt
        };
    }

    public async Task<List<TaskResponseDto>> GetTasksScopedAsync(Guid? bolmeId, Guid? muessiseId)
    {
        List<Guid> userIds;
        if (bolmeId.HasValue)
            userIds = await _context.Users.Where(u => u.BolmeId == bolmeId).Select(u => u.Id).ToListAsync();
        else if (muessiseId.HasValue)
            userIds = await _context.Users.Where(u => u.MuessiseId == muessiseId).Select(u => u.Id).ToListAsync();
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
            result.Add(await MapToResponseDto(id));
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
        var assignment = await _context.TaskAssignments
            .FirstOrDefaultAsync(a => a.TaskId == taskId && a.AssigneeId == userId);
        if (assignment != null && !assignment.IsSeen)
            assignment.IsSeen = true;

        var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId);
        if (task != null && task.CreatorId == userId && task.CreatorHasNewMessage)
            task.CreatorHasNewMessage = false;

        await _context.SaveChangesAsync();
    }

    public async Task<SubTaskDto> AddSubTaskAsync(Guid taskId, Guid requesterId, string title)
    {
        var task = await _context.Tasks.FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");

        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Yalnız yaradıcı alt tapşırıq əlavə edə bilər.");

        var subTask = new SubTask { TaskId = taskId, Title = title };
        _context.SubTasks.Add(subTask);
        await _context.SaveChangesAsync();

        return new SubTaskDto
        {
            Id = subTask.Id,
            Title = subTask.Title,
            IsCompleted = subTask.IsCompleted,
            ApprovalStatus = subTask.ApprovalStatus.ToString(),
            CreatedAt = subTask.CreatedAt
        };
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

        return new SubTaskDto
        {
            Id = subTask.Id,
            Title = subTask.Title,
            IsCompleted = subTask.IsCompleted,
            ApprovalStatus = subTask.ApprovalStatus.ToString(),
            CreatedAt = subTask.CreatedAt
        };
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
            .Where(a => !a.IsMelumat)
            .Select(a => a.AssigneeId)
            .ToHashSet();
        if (selectedIds.Any(id => !eligibleIds.Contains(id)))
            throw new UnauthorizedAccessException("İcraçı əsas tapşırığın təyinatlı icraçılarından olmalıdır.");

        _context.Set<SubTaskAssignment>().RemoveRange(subTask.AssigneeAssignments);
        subTask.AssigneeAssignments = selectedIds
            .Select(id => new SubTaskAssignment
            {
                SubTaskId = subTaskId,
                AssigneeId = id
            })
            .ToList();
        subTask.AssigneeId = selectedIds.Count > 0 ? selectedIds[0] : null;
        NotificationWriter.Add(
            _context,
            newAssigneeIds,
            requesterId,
            "subtask_assigned",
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
            .Select(id => new SubTaskAssigneeDto
            {
                UserId = id,
                FullName = assignees[id].FullName,
                Login = assignees[id].UserName ?? string.Empty
            })
            .ToList();

        return new SubTaskDto
        {
            Id = subTask.Id,
            Title = subTask.Title,
            IsCompleted = subTask.IsCompleted,
            ApprovalStatus = subTask.ApprovalStatus.ToString(),
            CreatedAt = subTask.CreatedAt,
            AssigneeId = subTask.AssigneeId,
            AssigneeName = subTask.Assignee?.FullName,
            AssigneeLogin = subTask.Assignee?.UserName,
            Assignees = assigneeDtos
        };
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
            task.Assignments.Any(a => a.AssigneeId == requesterId && !a.IsMelumat);
        if (!isAssignedExecutor)
            throw new UnauthorizedAccessException("Alt tapşırığı yalnız təyin olunmuş icraçı təsdiqə göndərə bilər.");
        if (subTask.ApprovalStatus is SubTaskApprovalStatus.AwaitingApproval or SubTaskApprovalStatus.Approved)
            throw new InvalidOperationException("Alt tapşırıq artıq təsdiq gözləyir və ya təsdiqlənib.");

        subTask.ApprovalStatus = SubTaskApprovalStatus.AwaitingApproval;
        subTask.SubmittedById = requesterId;
        subTask.SubmittedAt = DateTime.UtcNow;
        subTask.ReviewedById = null;
        subTask.ReviewedAt = null;
        NotificationWriter.Add(
            _context,
            [task.CreatorId],
            requesterId,
            "subtask_approval_requested",
            "Alt tapşırıq təsdiq gözləyir",
            $"İcraçı alt tapşırığın tamamlanmasını təsdiqə göndərdi: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();

        return ToSubTaskDto(subTask);
    }

    public async Task<SubTaskDto> ReviewSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, bool approve)
    {
        var task = await _context.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId)
            ?? throw new KeyNotFoundException("Task tapılmadı.");
        if (task.CreatorId != requesterId)
            throw new UnauthorizedAccessException("Alt tapşırığı yalnız tapşırıq yaradıcısı yoxlaya bilər.");

        var subTask = await _context.SubTasks
            .Include(s => s.Assignee)
            .Include(s => s.AssigneeAssignments)
                .ThenInclude(a => a.Assignee)
            .FirstOrDefaultAsync(s => s.Id == subTaskId && s.TaskId == taskId)
            ?? throw new KeyNotFoundException("Alt tapşırıq tapılmadı.");
        if (subTask.ApprovalStatus != SubTaskApprovalStatus.AwaitingApproval)
            throw new InvalidOperationException("Yalnız təsdiq gözləyən alt tapşırığa baxıla bilər.");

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
            approve ? "subtask_approved" : "subtask_returned",
            approve ? "Alt tapşırıq təsdiqləndi" : "Alt tapşırıq düzəliş üçün qaytarıldı",
            approve
                ? $"Rəhbər alt tapşırığı təsdiqlədi: {subTask.Title}"
                : $"Rəhbər alt tapşırığı düzəliş üçün geri qaytardı: {subTask.Title}",
            "subtask",
            subTaskId);
        await _context.SaveChangesAsync();
        await _context.Entry(subTask).Reference(s => s.CompletedBy).LoadAsync();

        return ToSubTaskDto(subTask);
    }

    private static SubTaskDto ToSubTaskDto(SubTask subTask) => new()
    {
        Id = subTask.Id,
        Title = subTask.Title,
        IsCompleted = subTask.IsCompleted,
        ApprovalStatus = subTask.ApprovalStatus.ToString(),
        CreatedAt = subTask.CreatedAt,
        AssigneeId = subTask.AssigneeId,
        AssigneeName = subTask.Assignee?.FullName,
        AssigneeLogin = subTask.Assignee?.UserName,
        Assignees = subTask.AssigneeAssignments.Select(a => new SubTaskAssigneeDto
        {
            UserId = a.AssigneeId,
            FullName = a.Assignee.FullName,
            Login = a.Assignee.UserName ?? string.Empty
        }).ToList(),
        SubmittedById = subTask.SubmittedById,
        SubmittedAt = subTask.SubmittedAt,
        ReviewedById = subTask.ReviewedById,
        ReviewedAt = subTask.ReviewedAt,
        CompletedById = subTask.CompletedById,
        CompletedByName = subTask.CompletedBy?.FullName,
        CompletedByLogin = subTask.CompletedBy?.UserName
    };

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

    private async Task<TaskResponseDto> MapToResponseDto(Guid taskId)
    {
        var task = await _context.Tasks
            .Include(t => t.Creator)
            .Include(t => t.Assignments)
                .ThenInclude(a => a.Assignee)
            .Include(t => t.Comments)
                .ThenInclude(c => c.Author)
            .Include(t => t.Files)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.Assignee)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.AssigneeAssignments)
                    .ThenInclude(a => a.Assignee)
            .Include(t => t.SubTasks)
                .ThenInclude(s => s.CompletedBy)
            .FirstAsync(t => t.Id == taskId);

        return new TaskResponseDto
        {
            Id = task.Id,
            Title = task.Title,
            Description = task.Description,
            Priority = task.Priority.ToString(),
            Deadline = task.Deadline,
            Note = task.Note,
            CreatedAt = task.CreatedAt,
            IsSelfAssigned = task.IsSelfAssigned,
            IsCompleted = task.IsCompleted,
            CompletedAt = task.CompletedAt,
            CreatorName = task.Creator.FullName,
            CreatorLogin = task.Creator.UserName ?? string.Empty,
            Oxumamislar = task.Assignments
                .Where(a => !a.IsSeen)
                .Select(a => a.Assignee.UserName ?? string.Empty)
                .Concat(task.CreatorHasNewMessage
                    ? new[] { task.Creator.UserName ?? string.Empty }
                    : Array.Empty<string>())
                .ToList(),
            Assignees = task.Assignments
                .OrderByDescending(a => a.IsNezaretci)
                .ThenBy(a => a.IsMelumat)
                .Select(a => new AssigneeDto
                {
                    UserId = a.AssigneeId,
                    FullName = a.Assignee.FullName,
                    Login = a.Assignee.UserName ?? string.Empty,
                    Status = a.Status.ToString(),
                    IsNezaretci = a.IsNezaretci,
                    IsMelumat = a.IsMelumat,
                    MelumatQebul = a.MelumatQebul,
                    MelumatQebulTarixi = a.MelumatQebulTarixi
                }).ToList(),
            Comments = task.Comments
                .OrderBy(c => c.CreatedAt)
                .Select(c => new CommentDto
                {
                    Id = c.Id,
                    AuthorName = c.Author.FullName,
                    AuthorLogin = c.Author.UserName ?? string.Empty,
                    Text = c.Text,
                    FileName = c.FileName,
                    FileSize = c.FileSize,
                    ContentType = c.ContentType,
                    Base64Data = c.Base64Data,
                    CreatedAt = c.CreatedAt
                }).ToList(),
            SubTasks = task.SubTasks
                .OrderBy(s => s.CreatedAt)
                .Select(s => new SubTaskDto
                {
                    Id = s.Id,
                    Title = s.Title,
                    IsCompleted = s.IsCompleted,
                    ApprovalStatus = s.ApprovalStatus.ToString(),
                    CreatedAt = s.CreatedAt,
                    AssigneeId = s.AssigneeId,
                    AssigneeName = s.Assignee?.FullName,
                    AssigneeLogin = s.Assignee?.UserName,
                    Assignees = s.AssigneeAssignments.Select(a => new SubTaskAssigneeDto
                    {
                        UserId = a.AssigneeId,
                        FullName = a.Assignee.FullName,
                        Login = a.Assignee.UserName ?? string.Empty
                    }).ToList(),
                    SubmittedById = s.SubmittedById,
                    SubmittedAt = s.SubmittedAt,
                    ReviewedById = s.ReviewedById,
                    ReviewedAt = s.ReviewedAt,
                    CompletedById = s.CompletedById,
                    CompletedByName = s.CompletedBy?.FullName,
                    CompletedByLogin = s.CompletedBy?.UserName
                }).ToList(),
            Files = task.Files.Select(f => new TaskFileDto
            {
                Id = f.Id,
                FileName = f.FileName,
                FileSize = f.FileSize,
                ContentType = f.ContentType,
                Base64Data = f.Base64Data
            }).ToList()
        };
    }

}
