namespace app.Domain.Errors;

public enum DomainErrorKind
{
    Unknown = 0,
    AccessDenied = 1,
    MembershipRequired = 2,
    NotFound = 3,
    Duplicate = 4,
    InvalidState = 5,
    VersionConflict = 6,
    Expired = 7,
    BusinessRuleViolation = 8,
    Validation = 9
}
