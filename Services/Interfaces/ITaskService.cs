using TaskApi.Services;

public interface ITaskService
{
    Task<TaskResponseDto> CreateTaskAsync(CreateTaskDto dto, Guid creatorId);
    Task<List<TaskResponseDto>> GetMyTasksAsync(Guid userId);
    Task<List<TaskResponseDto>> GetAssignedToMeAsync(Guid userId);
    Task<List<TaskResponseDto>> GetAllTasksAsync();
    Task<ServiceResult<List<TaskResponseDto>>> GetAllTasksForAdminAsync(Guid userId);
    Task<ServiceResult<List<TaskResponseDto>>> GetTasksInScopeAsync(Guid userId);
    Task<TaskResponseDto> GetByIdAsync(Guid taskId, Guid requesterId);
    Task<TaskResponseDto> UpdateTaskAsync(Guid taskId, UpdateTaskDto dto, Guid requesterId);
    Task<TaskResponseDto> DelegateTaskAsync(Guid taskId, List<Guid> assigneeIds, Guid requesterId);
    Task UpdateStatusAsync(Guid taskId, Guid userId, TaskItemStatus status);
    Task AcceptMelumatAsync(Guid taskId, Guid userId);
    Task CompleteTaskAsync(Guid taskId, Guid requesterId, bool value = true);
    Task<CommentDto> AddCommentAsync(Guid taskId, Guid authorId, AddCommentDto dto);
    Task DeleteAsync(Guid taskId, Guid requesterId);
    Task<List<TaskResponseDto>> GetTasksScopedAsync(Guid? bolmeId, Guid? muessiseId);
    Task MarkAsReadAsync(Guid taskId, Guid userId);
    Task<SubTaskDto> AddSubTaskAsync(Guid taskId, Guid requesterId, string title);
    Task<SubTaskDto> UpdateSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, string title);
    Task<SubTaskDto> AssignSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, List<Guid> assigneeIds);
    Task<SubTaskDto> SubmitSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId);
    Task<SubTaskDto> WithdrawSubTaskSubmissionAsync(Guid taskId, Guid subTaskId, Guid requesterId);
    Task<SubTaskDto> ReviewSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId, bool approve);
    Task DeleteSubTaskAsync(Guid taskId, Guid subTaskId, Guid requesterId);
}
