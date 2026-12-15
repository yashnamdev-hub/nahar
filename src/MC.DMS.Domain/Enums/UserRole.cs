namespace MC.DMS.Domain.Enums;

/// <summary>
/// Represents the explicit role hierarchy in the MC Ludhiana DMS system.
/// </summary>
public enum UserRole
{
    SuperAdmin = 1,
    DepartmentAdmin = 2,
    DepartmentHoD = 3,
    DepartmentMaker = 4,
    DepartmentChecker = 5,
    AgencyAdmin = 6,
    AgencyMaker = 7,
    AgencyChecker = 8,
    Supervisor = 9
}

