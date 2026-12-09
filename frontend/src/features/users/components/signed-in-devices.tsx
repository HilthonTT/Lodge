"use client";

import { Loader2, LogOut, Monitor, Smartphone, Tablet } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { toast } from "sonner";

import { ErrorState } from "@/components/shared/state";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useSession } from "@/features/auth/session-provider";
import { hasErrorCode, useApiErrorMessage } from "@/i18n/api-errors";
import { formatMediumDate, formatRelativeTime } from "@/lib/dates";
import type { SignInSession } from "@/types/api";

import { useRevokeOtherSessions, useRevokeSession, useSignInSessions } from "../hooks/use-user";

/** Phone, tablet or computer, guessed from the user agent (the API's `device` says "iOS" for both iPhone and iPad). */
function DeviceIcon({ session }: { session: SignInSession }) {
  const agent = session.userAgent ?? session.device;
  const Icon = /ipad|tablet/i.test(agent) ? Tablet : /iphone|ipod|android|mobile/i.test(agent) ? Smartphone : Monitor;
  return (
    <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-accent text-accent-foreground">
      <Icon className="size-5" aria-hidden="true" />
    </span>
  );
}

type Pending = { kind: "one"; session: SignInSession } | { kind: "others" } | null;

/** "Where you're signed in": every active session, with per-device and "all other devices" sign-out. */
export function SignedInDevices() {
  const t = useTranslations("settings.security.sessions");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const errorMessage = useApiErrorMessage();
  const { signOut } = useSession();
  const sessions = useSignInSessions();
  const revoke = useRevokeSession();
  const revokeOthers = useRevokeOtherSessions();
  const [pending, setPending] = useState<Pending>(null);

  const others = sessions.data?.filter((s) => !s.isCurrent) ?? [];
  const busy = revoke.isPending || revokeOthers.isPending;

  const confirm = () => {
    const target = pending;
    setPending(null);
    if (!target) return;
    if (target.kind === "others") {
      revokeOthers.mutate(undefined, {
        onSuccess: () => toast.success(t("signedOutOthers")),
        onError: (error) => toast.error(t("signOutError"), { description: errorMessage(error) }),
      });
      return;
    }
    const { session } = target;
    if (session.isCurrent) {
      // The logout endpoint revokes this session and clears the cookies in one go.
      void signOut({ redirectTo: "/" });
      return;
    }
    revoke.mutate(session.id, {
      onSuccess: () => toast.success(t("signedOut", { device: session.device })),
      onError: (error) => {
        // Already gone (expired or signed out elsewhere): the refetch removes it from the list.
        if (hasErrorCode(error, "Session.NotFound")) toast.info(errorMessage(error));
        else toast.error(t("signOutError"), { description: errorMessage(error) });
      },
    });
  };

  return (
    <section className="grid gap-4 py-6" aria-labelledby="devices-heading">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="grid max-w-xl gap-1">
          <h2 id="devices-heading" className="font-medium">
            {t("title")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("description")}</p>
        </div>
        {others.length > 0 && (
          <Button size="sm" variant="outline" onClick={() => setPending({ kind: "others" })} disabled={busy}>
            {revokeOthers.isPending ? <Loader2 className="animate-spin" aria-hidden="true" /> : <LogOut aria-hidden="true" />}
            {t("signOutOthers")}
          </Button>
        )}
      </div>

      {sessions.isPending ? (
        <ul className="grid gap-2" role="status" aria-label={t("loading")}>
          {Array.from({ length: 2 }, (_, i) => (
            <li key={i} className="flex items-center gap-4 rounded-xl border px-4 py-3">
              <Skeleton className="size-10 rounded-xl" />
              <div className="grid flex-1 gap-2">
                <Skeleton className="h-4 w-40" />
                <Skeleton className="h-3 w-64" />
              </div>
            </li>
          ))}
        </ul>
      ) : sessions.isError ? (
        <ErrorState
          title={t("loadError")}
          description={errorMessage(sessions.error)}
          action={
            <Button variant="outline" onClick={() => sessions.refetch()}>
              {tCommon("tryAgain")}
            </Button>
          }
        />
      ) : (
        <>
          <ul className="grid gap-2" aria-labelledby="devices-heading">
            {sessions.data.map((session) => {
              const lastUsed = new Date(session.lastUsedOnUtc);
              const created = new Date(session.createdOnUtc);
              const removing = revoke.isPending && revoke.variables === session.id;
              return (
                <li
                  key={session.id}
                  className="flex flex-wrap items-center gap-x-4 gap-y-3 rounded-xl border px-4 py-3"
                  data-testid="signed-in-device"
                >
                  <DeviceIcon session={session} />
                  <div className="grid min-w-0 flex-1 gap-0.5">
                    <p className="flex flex-wrap items-center gap-2 text-sm font-medium">
                      <span className="truncate" title={session.userAgent ?? undefined}>
                        {session.device}
                      </span>
                      {session.isCurrent && <Badge variant="success">{t("thisDevice")}</Badge>}
                    </p>
                    <p className="text-sm text-muted-foreground">
                      {session.ipAddress && <>{t("ipAddress", { address: session.ipAddress })} · </>}
                      <time dateTime={session.lastUsedOnUtc} suppressHydrationWarning>
                        {t("lastActive", { time: formatRelativeTime(lastUsed, locale) })}
                      </time>
                    </p>
                    <p className="text-xs text-muted-foreground">
                      <time dateTime={session.createdOnUtc} suppressHydrationWarning>
                        {t("signedInOn", { date: formatMediumDate(created, locale) })}
                      </time>
                    </p>
                  </div>
                  <Button
                    size="sm"
                    variant="ghost"
                    onClick={() => setPending({ kind: "one", session })}
                    disabled={busy}
                    aria-label={`${t("signOut")}: ${session.device}`}
                  >
                    {removing ? <Loader2 className="animate-spin" aria-hidden="true" /> : <LogOut aria-hidden="true" />}
                    {t("signOut")}
                  </Button>
                </li>
              );
            })}
          </ul>
          {others.length === 0 && <p className="text-sm text-muted-foreground">{t("onlyThisDevice")}</p>}
        </>
      )}

      <AlertDialog open={pending !== null} onOpenChange={(open) => !open && setPending(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {pending?.kind === "others"
                ? t("signOutOthersTitle")
                : pending?.session.isCurrent
                  ? t("signOutCurrentTitle")
                  : t("signOutTitle", { device: pending?.session.device ?? "" })}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {pending?.kind === "others"
                ? t("signOutOthersDescription", { count: others.length })
                : pending?.session.isCurrent
                  ? t("signOutCurrentDescription")
                  : t("signOutDescription")}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{tCommon("cancel")}</AlertDialogCancel>
            <AlertDialogAction variant="destructive" onClick={confirm}>
              {pending?.kind === "others" ? t("signOutOthers") : t("signOutConfirm")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </section>
  );
}
