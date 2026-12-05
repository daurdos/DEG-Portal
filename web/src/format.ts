export type EnrollmentStatus = "Applied" | "Enrolled" | "Completed" | "NotCompleted" | "Rejected";

export type CourseSummary = {
  id: string;
  index: string;
  title: string;
  language: "kk" | "ru" | "en";
  hours: number;
  startDate: string | null;
  endDate: string | null;
  price: number | null;
  isPublished: boolean;
  enrollmentOpen: boolean;
  teachers: { userId: string; fullName: string }[];
  myEnrollment: { id: string; status: EnrollmentStatus; isPaid: boolean } | null;
};

export type CourseFull = CourseSummary & {
  description: string;
  syllabus: string;
  plan: string;
  schedule: string;
};

export type EnrollmentRow = {
  id: string;
  userId: string;
  fullName: string;
  email: string | null;
  hasEds: boolean;
  status: EnrollmentStatus;
  isPaid: boolean;
  createdAt: string;
  statusChangedAt: string;
};

export const languageRu: Record<string, string> = { kk: "казахский", ru: "русский", en: "английский" };

export const statusRu: Record<EnrollmentStatus, string> = {
  Applied: "записан",
  Enrolled: "зачислен",
  Completed: "завершил",
  NotCompleted: "не завершил",
  Rejected: "отклонён",
};

export const statusClass: Record<EnrollmentStatus, string> = {
  Applied: "badge warn",
  Enrolled: "badge",
  Completed: "badge ok",
  NotCompleted: "badge bad",
  Rejected: "badge light",
};

/** «2027-02-03» → «03.02.2027» */
export function fmtDate(d: string | null): string {
  if (!d) return "";
  const [y, m, day] = d.slice(0, 10).split("-");
  return `${day}.${m}.${y}`;
}

export function fmtDates(start: string | null, end: string | null): string {
  if (start && end && start === end) return fmtDate(start);
  if (start && end) return `${fmtDate(start)} - ${fmtDate(end)}`;
  if (start) return `с ${fmtDate(start)}`;
  return "даты уточняются";
}

export function fmtDateTime(d: string | null): string {
  return d ? new Date(d).toLocaleString("ru-RU") : "-";
}

export function fmtPrice(p: number | null): string {
  if (p === null || p === undefined) return "";
  if (p === 0) return "бесплатно";
  return `${p.toLocaleString("ru-RU")} ₸`;
}

export type CertificateStatus = "Draft" | "Valid" | "Revoked" | "Historical";

export type Signature = {
  id?: string;
  role: "Teacher" | "Director";
  signerName: string;
  signerBin: string | null;
  signerOrg: string | null;
  signedAt: string;
  hasTimestamp: boolean;
  valid?: boolean;
};

export type Certificate = {
  id: string;
  number: string;
  hasPrintedNumber: boolean;
  fullName: string;
  courseTitle: string;
  courseIndex: string | null;
  courseId: string | null;
  hours: number;
  startDate: string | null;
  endDate: string | null;
  language: string;
  status: CertificateStatus;
  issueDate: string | null;
  issuedAt: string | null;
  revokedAt: string | null;
  revokeReason: string | null;
  signatures: Signature[];
};

export const certStatusRu: Record<CertificateStatus, string> = {
  Draft: "собираются подписи",
  Valid: "действителен",
  Revoked: "отозван",
  Historical: "выдан до запуска системы",
};

export const certStatusClass: Record<CertificateStatus, string> = {
  Draft: "badge warn",
  Valid: "badge ok",
  Revoked: "badge bad",
  Historical: "badge light",
};

export const roleRu = { Teacher: "Преподаватель", Director: "Генеральный директор" } as const;
