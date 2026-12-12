namespace TaskApi.Domain.Enums;

public enum AuditEventType
{
    Login,
    UserCreated,
    CredentialsChanged,
    UserUpdated,
    UserDeleted,
    TaskCompleted,
    TaskStatusChanged,
    TaskCommented,
    SubtaskChanged,
    TaskCreated,
    TaskUpdated,
    TaskDeleted,
    AnnouncementSent,
    AnnouncementDeleted,
    InstitutionCreated,
    InstitutionUpdated,
    InstitutionDeleted,
    DepartmentCreated,
    DepartmentUpdated,
    DepartmentDeleted,
    ChatMessageSent,
    ChatMessageUpdated,
    ChatMessageDeleted,
    NoteCreated,
    NoteUpdated,
    NoteDeleted
}

public static class AuditEventTypeValues
{
    public static string ToStorageValue(this AuditEventType type) => type switch
    {
        AuditEventType.Login => "giris",
        AuditEventType.UserCreated => "istifadeci_yarat",
        AuditEventType.CredentialsChanged => "parol_deyis",
        AuditEventType.UserUpdated => "istifadeci_redakte",
        AuditEventType.UserDeleted => "istifadeci_sil",
        AuditEventType.TaskCompleted => "tapsirig_tamamla",
        AuditEventType.TaskStatusChanged => "tapsirig_status",
        AuditEventType.TaskCommented => "tapsirig_serh",
        AuditEventType.SubtaskChanged => "tapsirig_alt",
        AuditEventType.TaskCreated => "tapsirig_yarat",
        AuditEventType.TaskUpdated => "tapsirig_redakte",
        AuditEventType.TaskDeleted => "tapsirig_sil",
        AuditEventType.AnnouncementSent => "elan_gonder",
        AuditEventType.AnnouncementDeleted => "elan_sil",
        AuditEventType.InstitutionCreated => "muessise_yarat",
        AuditEventType.InstitutionUpdated => "muessise_redakte",
        AuditEventType.InstitutionDeleted => "muessise_sil",
        AuditEventType.DepartmentCreated => "bolme_yarat",
        AuditEventType.DepartmentUpdated => "bolme_redakte",
        AuditEventType.DepartmentDeleted => "bolme_sil",
        AuditEventType.ChatMessageSent => "mesaj",
        AuditEventType.ChatMessageUpdated => "mesaj_redakte",
        AuditEventType.ChatMessageDeleted => "mesaj_sil",
        AuditEventType.NoteCreated => "qeyd_yarat",
        AuditEventType.NoteUpdated => "qeyd_redakte",
        AuditEventType.NoteDeleted => "qeyd_sil",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}
