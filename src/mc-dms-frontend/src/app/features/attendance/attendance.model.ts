export interface AttendanceRecord {
  userId: string;
  fullName: string;
  departmentName: string;
  zoneName: string;
  isLoggedInToday: boolean;
  loginTime: string | null;
  lastActiveTime: string | null;
  ipAddress: string | null;
}

export interface PresentTodayStats {
  count: number;
  asOfDate: string;
}
