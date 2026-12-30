export type TeacherStatus = "None" | "Pending" | "Approved" | "Rejected";

export type Me = {
  id: string;
  fullName: string;
  email: string | null;
  hasEds: boolean;
  iinMasked: string | null;
  bin: string | null;
  organizationName: string | null;
  isAdmin: boolean;
  isSuperAdmin: boolean;
  isManager: boolean;
  isDirector: boolean;
  teacherStatus: TeacherStatus;
  mustChangePassword: boolean;
  viaEds: boolean;
  /** Доступ к админке: по ЭЦП, у суперадмина - и по паролю */
  canManage: boolean;
};

export class ApiError extends Error {
  status: number;
  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

export async function api<T>(path: string, options: { method?: string; body?: unknown } = {}): Promise<T> {
  const res = await fetch(path, {
    method: options.method ?? (options.body === undefined ? "GET" : "POST"),
    headers: options.body === undefined ? undefined : { "Content-Type": "application/json" },
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    credentials: "same-origin",
  });
  const text = await res.text();
  let data: unknown = null;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    data = null;
  }
  if (!res.ok) {
    const msg =
      (data && typeof data === "object" && "error" in data && typeof (data as { error: unknown }).error === "string"
        ? (data as { error: string }).error
        : null) ??
      (res.status === 429 ? "Слишком много попыток, подождите минуту" : `Ошибка ${res.status}`);
    throw new ApiError(res.status, msg);
  }
  return data as T;
}

export function errorText(e: unknown): string {
  return e instanceof Error ? e.message : "Что-то пошло не так";
}
