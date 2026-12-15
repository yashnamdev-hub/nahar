export enum UserRole {
  SuperAdmin = 'Super_Admin',
  DepartmentAdmin = 'Department_Admin',
  DepartmentHoD = 'Department_HoD',
  DepartmentMaker = 'Department_Maker',
  DepartmentChecker = 'Department_Checker',
  AgencyAdmin = 'Agency_Admin',
  AgencyMaker = 'Agency_Maker',
  AgencyChecker = 'Agency_Checker',
  Supervisor = 'Supervisor',
  // Backward compatibility aliases
  Operator = 'Operator',
  Staff = 'Staff',
  DepartmentHead = 'Department_Head',
  ZonalAdmin = 'Zonal_Admin',
}

export const ROLE_LEVELS: Record<string, number> = {
  [UserRole.SuperAdmin]: 1,
  [UserRole.DepartmentAdmin]: 2,
  [UserRole.DepartmentHoD]: 3,
  [UserRole.DepartmentMaker]: 4,
  [UserRole.DepartmentChecker]: 5,
  [UserRole.AgencyAdmin]: 6,
  [UserRole.AgencyMaker]: 7,
  [UserRole.AgencyChecker]: 8,
  [UserRole.Supervisor]: 9,
  // Backward compatibility
  '1': 1,
  '2': 2,
  '3': 3,
  '4': 4,
  '5': 5,
  '6': 6,
  '7': 7,
  '8': 8,
  '9': 9,
};

export interface User {
  id: string;
  userId?: string | number;
  username: string;
  email: string;
  fullName: string;
  role: UserRole;
  roleId?: number;
  roleName?: string;
  roleLevel: number;
  departmentId: string;
  departmentName: string;
  zoneId: string;
  zoneName: string;
  avatarUrl?: string;
  languagePreference: 'en' | 'pa';
}
