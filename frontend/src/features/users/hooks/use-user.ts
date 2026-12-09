"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { useRefreshSession } from "@/features/auth/hooks/use-auth-mutations";
import { useSession } from "@/features/auth/session-provider";
import { getBrowserHttp } from "@/lib/api/browser";
import { ApiError } from "@/lib/api/client";
import { queryKeys } from "@/lib/query-keys";
import type {
  DeleteAccountRequest,
  DisableTwoFactorRequest,
  RecoveryCodesResponse,
  TwoFactorSetupResponse,
  User,
} from "@/types/api";

import { usersApi } from "../api/users";

function requireUser(userId: string | undefined): string {
  if (!userId) throw new ApiError("Please sign in again to continue.", { status: 401, messageKey: "signInAgain" });
  return userId;
}

/** The signed-in user's profile (GET /users/auth). */
export function useCurrentUser() {
  const { session } = useSession();
  return useQuery({
    queryKey: queryKeys.users.me,
    queryFn: () => usersApi.me(getBrowserHttp()),
    enabled: session !== null,
  });
}

/** After a profile change: reload the user and swap the token, so the navbar shows the new name/avatar. */
function useAfterProfileChange() {
  const queryClient = useQueryClient();
  const refreshSession = useRefreshSession();
  return async (userId: string) => {
    await queryClient.invalidateQueries({ queryKey: queryKeys.users.me });
    await queryClient.invalidateQueries({ queryKey: queryKeys.users.profile(userId) });
    await refreshSession();
  };
}

type ProfilePatch = { user: User } & Partial<Pick<User, "firstName" | "lastName" | "bio">>;

/** PUT /users/{id}. Sends the current name and imageId back; `bio: null` leaves the bio unchanged. */
export function useUpdateProfile() {
  const queryClient = useQueryClient();
  const { updateSession } = useSession();
  const afterChange = useAfterProfileChange();
  return useMutation<void, ApiError, ProfilePatch>({
    mutationFn: ({ user, firstName = user.firstName, lastName = user.lastName, bio = null }) =>
      usersApi.update(getBrowserHttp(), user.id, { firstName, lastName, imageId: user.imageId, bio }),
    onSuccess: async (_, { user, firstName = user.firstName, lastName = user.lastName, bio }) => {
      queryClient.setQueryData<User>(queryKeys.users.me, {
        ...user,
        firstName,
        lastName,
        bio: bio === undefined ? user.bio : bio || null,
      });
      updateSession({ name: `${firstName} ${lastName}` });
      await afterChange(user.id);
    },
  });
}

export function useUploadAvatar() {
  const { session } = useSession();
  const afterChange = useAfterProfileChange();
  return useMutation<string, ApiError, File>({
    mutationFn: async (file) =>
      (await usersApi.uploadAvatar(getBrowserHttp(), requireUser(session?.userId), file)).avatarUrl,
    onSuccess: () => afterChange(requireUser(session?.userId)),
  });
}

export function useDeleteAvatar() {
  const { session } = useSession();
  const afterChange = useAfterProfileChange();
  return useMutation<void, ApiError, void>({
    mutationFn: () => usersApi.deleteAvatar(getBrowserHttp(), requireUser(session?.userId)),
    onSuccess: () => afterChange(requireUser(session?.userId)),
  });
}

/** Changing the password signs out every other session; this one stays. */
export function useChangePassword() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  return useMutation<void, ApiError, { currentPassword: string; password: string }>({
    mutationFn: (body) => usersApi.changePassword(getBrowserHttp(), requireUser(session?.userId), body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.users.sessions }),
  });
}

export function useSetupTwoFactor() {
  const { session } = useSession();
  return useMutation<TwoFactorSetupResponse, ApiError, void>({
    mutationFn: () => usersApi.setupTwoFactor(getBrowserHttp(), requireUser(session?.userId)),
  });
}

/** Enabling, disabling and new recovery codes all change `twoFactorEnabled`, so refresh the user and token. */
function useTwoFactorChanged() {
  const queryClient = useQueryClient();
  const refreshSession = useRefreshSession();
  return async () => {
    await queryClient.invalidateQueries({ queryKey: queryKeys.users.me });
    await refreshSession();
  };
}

export function useEnableTwoFactor() {
  const { session } = useSession();
  const changed = useTwoFactorChanged();
  return useMutation<RecoveryCodesResponse, ApiError, string>({
    mutationFn: (code) => usersApi.enableTwoFactor(getBrowserHttp(), requireUser(session?.userId), code),
    onSuccess: changed,
  });
}

export function useDisableTwoFactor() {
  const { session } = useSession();
  const changed = useTwoFactorChanged();
  return useMutation<void, ApiError, DisableTwoFactorRequest>({
    mutationFn: (body) => usersApi.disableTwoFactor(getBrowserHttp(), requireUser(session?.userId), body),
    onSuccess: changed,
  });
}

export function useRegenerateRecoveryCodes() {
  const { session } = useSession();
  return useMutation<RecoveryCodesResponse, ApiError, string>({
    mutationFn: (code) => usersApi.regenerateRecoveryCodes(getBrowserHttp(), requireUser(session?.userId), code),
  });
}

/** Where the user is signed in (GET /users/me/sessions). */
export function useSignInSessions() {
  const { session } = useSession();
  return useQuery({
    queryKey: queryKeys.users.sessions,
    queryFn: () => usersApi.sessions(getBrowserHttp()),
    enabled: session !== null,
  });
}

/** Signs one session out. For this browser's own session use `signOut()` instead. */
export function useRevokeSession() {
  const queryClient = useQueryClient();
  return useMutation<void, ApiError, string>({
    mutationFn: (sessionId) => usersApi.revokeSession(getBrowserHttp(), sessionId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.users.sessions }),
  });
}

export function useRevokeOtherSessions() {
  const queryClient = useQueryClient();
  return useMutation<void, ApiError, void>({
    mutationFn: () => usersApi.revokeOtherSessions(getBrowserHttp()),
    onSettled: () => queryClient.invalidateQueries({ queryKey: queryKeys.users.sessions }),
  });
}

/** Deletes the account. The caller signs out afterwards (every session is already revoked). */
export function useDeleteAccount() {
  return useMutation<void, ApiError, DeleteAccountRequest>({
    mutationFn: (body) => usersApi.deleteAccount(getBrowserHttp(), body),
  });
}

/** `lodge-data-2026-12-09.json` from the response, or the same pattern with today's date. */
function exportFileName(contentDisposition: string): string {
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(contentDisposition);
  if (match?.[1]) return decodeURIComponent(match[1]);
  const now = new Date();
  const pad = (n: number) => String(n).padStart(2, "0");
  return `lodge-data-${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}.json`;
}

/** Downloads the data export: fetched with the bearer token, then saved through an object URL. */
export function useExportData() {
  return useMutation<string, ApiError, void>({
    mutationFn: async () => {
      const { blob, contentDisposition } = await usersApi.exportData(getBrowserHttp());
      const fileName = exportFileName(contentDisposition);
      const url = URL.createObjectURL(blob);
      try {
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        document.body.append(link);
        link.click();
        link.remove();
      } finally {
        // Give the browser a moment to start the download before releasing the blob.
        window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
      }
      return fileName;
    },
  });
}
