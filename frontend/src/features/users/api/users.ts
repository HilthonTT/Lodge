import type { Http } from "@/lib/api/client";
import type {
  AvatarResponse,
  DeleteAccountRequest,
  DisableTwoFactorRequest,
  PublicProfile,
  RecoveryCodesResponse,
  SignInSession,
  TwoFactorSetupResponse,
  UpdateUserRequest,
  User,
} from "@/types/api";

const userPath = (userId: string) => `/users/${encodeURIComponent(userId)}`;

export const usersApi = {
  me: (http: Http) => http.get<User>("/users/auth").then((r) => r.data),

  /** Anonymous public profile. */
  profile: (http: Http, userId: string) =>
    http.get<PublicProfile>(`${userPath(userId)}/profile`).then((r) => r.data),

  update: (http: Http, userId: string, body: UpdateUserRequest) =>
    http.put<void>(userPath(userId), body).then(() => undefined),

  changePassword: (http: Http, userId: string, body: { currentPassword: string; password: string }) =>
    http.put<void>(`${userPath(userId)}/change-password`, body).then(() => undefined),

  uploadAvatar: (http: Http, userId: string, file: File) => {
    const form = new FormData();
    form.append("file", file);
    return http.post<AvatarResponse>(`${userPath(userId)}/avatar`, form).then((r) => r.data);
  },

  deleteAvatar: (http: Http, userId: string) =>
    http.delete<void>(`${userPath(userId)}/avatar`).then(() => undefined),

  setupTwoFactor: (http: Http, userId: string) =>
    http.post<TwoFactorSetupResponse>(`${userPath(userId)}/two-factor/setup`).then((r) => r.data),

  enableTwoFactor: (http: Http, userId: string, code: string) =>
    http.post<RecoveryCodesResponse>(`${userPath(userId)}/two-factor/enable`, { code }).then((r) => r.data),

  disableTwoFactor: (http: Http, userId: string, body: DisableTwoFactorRequest) =>
    http.post<void>(`${userPath(userId)}/two-factor/disable`, body).then(() => undefined),

  regenerateRecoveryCodes: (http: Http, userId: string, code: string) =>
    http
      .post<RecoveryCodesResponse>(`${userPath(userId)}/two-factor/recovery-codes`, { code })
      .then((r) => r.data),

  /** Where the user is signed in, most recently used first. */
  sessions: (http: Http) => http.get<SignInSession[]>("/users/me/sessions").then((r) => r.data),

  revokeSession: (http: Http, sessionId: string) =>
    http.delete<void>(`/users/me/sessions/${encodeURIComponent(sessionId)}`).then(() => undefined),

  revokeOtherSessions: (http: Http) =>
    http.post<void>("/users/me/sessions/revoke-others").then(() => undefined),

  deleteAccount: (http: Http, body: DeleteAccountRequest) =>
    http.delete<void>("/users/me", { data: body }).then(() => undefined),

  /** The user's personal data as a JSON file. */
  exportData: (http: Http) =>
    http
      .get<Blob>("/users/me/export", { responseType: "blob", timeout: 60_000 })
      .then((r) => ({ blob: r.data, contentDisposition: String(r.headers["content-disposition"] ?? "") })),
};
