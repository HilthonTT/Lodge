"use client";

import { AlertTriangle, Download, Loader2, Trash2 } from "lucide-react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import { useState } from "react";
import { toast } from "sonner";

import { ErrorState } from "@/components/shared/state";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Field } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Skeleton } from "@/components/ui/skeleton";
import { FormError } from "@/features/auth/components/form-error";
import { OneTimeCodeInput } from "@/features/auth/components/one-time-code-input";
import { PasswordInput } from "@/features/auth/components/password-input";
import { ONE_TIME_CODE_LENGTH } from "@/features/auth/schemas";
import { useSession } from "@/features/auth/session-provider";
import { hasErrorCode, useApiErrorMessage } from "@/i18n/api-errors";
import type { User } from "@/types/api";

import { useCurrentUser, useDeleteAccount, useExportData } from "../hooks/use-user";

/** 409 reasons the API gives for refusing a deletion, with where to go to resolve each one. */
const BLOCKERS = [
  { code: "Account.HasUpcomingStays", key: "stays", href: "/bookings" },
  { code: "Account.HasUpcomingExperienceBookings", key: "experienceBookings", href: "/bookings?tab=experiences" },
  { code: "Account.HasUpcomingHostedStays", key: "hostedStays", href: "/hosting/reservations" },
  { code: "Account.HasUpcomingHostedExperienceBookings", key: "hostedExperienceBookings", href: "/hosting/experiences" },
  { code: "Account.HasPendingPayouts", key: "pendingPayouts", href: "/hosting/payouts" },
] as const;

type Blocker = (typeof BLOCKERS)[number];

export function PrivacyData() {
  const t = useTranslations();
  const errorMessage = useApiErrorMessage();
  const { data: user, isPending, isError, error, refetch } = useCurrentUser();

  if (isPending) {
    return (
      <div className="grid gap-6" role="status" aria-label={t("settings.personalInfo.loading")}>
        {Array.from({ length: 2 }, (_, i) => (
          <div key={i} className="grid gap-2 border-b pb-6">
            <Skeleton className="h-4 w-40" />
            <Skeleton className="h-4 w-72" />
          </div>
        ))}
      </div>
    );
  }

  if (isError) {
    return (
      <ErrorState
        title={t("settings.personalInfo.loadError")}
        description={errorMessage(error)}
        action={
          <Button variant="outline" onClick={() => refetch()}>
            {t("common.tryAgain")}
          </Button>
        }
      />
    );
  }

  return (
    <div className="grid">
      <DownloadData />
      <DeleteAccount user={user} />
    </div>
  );
}

function DownloadData() {
  const t = useTranslations("settings.privacy.download");
  const errorMessage = useApiErrorMessage();
  const exportData = useExportData();

  const download = () =>
    exportData.mutate(undefined, {
      onSuccess: (fileName) => toast.success(t("done"), { description: fileName }),
      onError: (error) => toast.error(t("error"), { description: errorMessage(error) }),
    });

  return (
    <section
      className="flex flex-col gap-4 border-b py-6 pt-0 sm:flex-row sm:items-start sm:justify-between"
      aria-labelledby="download-heading"
    >
      <div className="grid max-w-xl gap-1">
        <h2 id="download-heading" className="font-medium">
          {t("title")}
        </h2>
        <p className="text-sm text-muted-foreground">{t("description")}</p>
      </div>
      <Button variant="outline" onClick={download} disabled={exportData.isPending} className="shrink-0">
        {exportData.isPending ? <Loader2 className="animate-spin" aria-hidden="true" /> : <Download aria-hidden="true" />}
        {exportData.isPending ? t("preparing") : t("button")}
      </Button>
    </section>
  );
}

function DeleteAccount({ user }: { user: User }) {
  const t = useTranslations("settings.privacy.delete");
  const [open, setOpen] = useState(false);

  return (
    <section
      className="flex flex-col gap-4 py-6 sm:flex-row sm:items-start sm:justify-between"
      aria-labelledby="delete-heading"
    >
      <div className="grid max-w-xl gap-1">
        <h2 id="delete-heading" className="font-medium">
          {t("title")}
        </h2>
        <p className="text-sm text-muted-foreground">{t("description")}</p>
      </div>
      <Button variant="destructive" onClick={() => setOpen(true)} className="shrink-0">
        <Trash2 aria-hidden="true" /> {t("button")}
      </Button>
      <DeleteAccountDialog user={user} open={open} onOpenChange={setOpen} />
    </section>
  );
}

function BlockerNotice({ blocker, onNavigate }: { blocker: Blocker; onNavigate: () => void }) {
  const t = useTranslations("settings.privacy.delete");
  return (
    <div role="alert" className="grid gap-2 rounded-xl border border-destructive/30 bg-destructive/5 p-4 text-sm">
      <p className="flex items-center gap-2 font-medium">
        <AlertTriangle className="size-4 text-destructive" aria-hidden="true" />
        {t("blockedTitle")}
      </p>
      <p className="text-muted-foreground">{t(`blockers.${blocker.key}`)}</p>
      <div>
        <Button asChild size="sm" variant="outline">
          <Link href={blocker.href} onClick={onNavigate}>
            {t(`blockerLinks.${blocker.key}`)}
          </Link>
        </Button>
      </div>
    </div>
  );
}

/**
 * Confirms with what the account has: its password, or (social-only accounts) the e-mail address
 * typed out, plus an authenticator code when two-step verification is on.
 */
function DeleteAccountDialog({
  user,
  open,
  onOpenChange,
}: {
  user: User;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const t = useTranslations("settings.privacy.delete");
  const tValidation = useTranslations("validation");
  const tCommon = useTranslations("common");
  const errorMessage = useApiErrorMessage();
  const { signOut } = useSession();
  const deleteAccount = useDeleteAccount();
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [code, setCode] = useState("");
  const [errors, setErrors] = useState<{ password?: string; confirmation?: string; code?: string }>({});

  const needsCode = user.twoFactorEnabled;
  const blocker = BLOCKERS.find((b) => hasErrorCode(deleteAccount.error, b.code));

  const change = (next: boolean) => {
    if (deleteAccount.isPending) return;
    if (!next) {
      setPassword("");
      setConfirmation("");
      setCode("");
      setErrors({});
      deleteAccount.reset();
    }
    onOpenChange(next);
  };

  const submit = () => {
    if (deleteAccount.isPending) return;
    const nextErrors: typeof errors = {};
    if (user.hasPassword) {
      if (!password) nextErrors.password = tValidation("passwordRequired");
    } else if (!confirmation.trim()) {
      nextErrors.confirmation = t("confirmationRequired");
    } else if (confirmation.trim().toLowerCase() !== user.email.toLowerCase()) {
      nextErrors.confirmation = t("confirmationMismatch");
    }
    if (needsCode && code.length !== ONE_TIME_CODE_LENGTH) {
      nextErrors.code = code ? tValidation("codeInvalid") : tValidation("codeRequired");
    }
    setErrors(nextErrors);
    if (Object.keys(nextErrors).length) return;

    deleteAccount.mutate(
      {
        password: user.hasPassword ? password : null,
        confirmation: user.hasPassword ? null : confirmation.trim(),
        code: needsCode ? code : null,
      },
      {
        onSuccess: async () => {
          onOpenChange(false);
          toast.success(t("deleted"), { description: t("deletedDescription") });
          // Every session is already revoked on the API; this clears the cookies and local state.
          await signOut({ redirectTo: "/" });
        },
        // A used TOTP code can't be sent again.
        onError: () => setCode(""),
      },
    );
  };

  return (
    <Dialog open={open} onOpenChange={change}>
      <DialogContent className="max-h-[90dvh] overflow-y-auto">
        <form
          noValidate
          className="grid gap-5"
          onSubmit={(event) => {
            event.preventDefault();
            submit();
          }}
        >
          <DialogHeader>
            <DialogTitle>{t("dialogTitle")}</DialogTitle>
            <DialogDescription>{t("dialogDescription")}</DialogDescription>
          </DialogHeader>
          <ul className="grid list-disc gap-1.5 pl-5 text-sm text-muted-foreground">
            <li>{t("consequenceProfile")}</li>
            <li>{t("consequenceListings")}</li>
            <li>{t("consequenceKept")}</li>
            <li>{t("consequenceEmail", { email: user.email })}</li>
          </ul>

          {blocker ? (
            <BlockerNotice blocker={blocker} onNavigate={() => change(false)} />
          ) : (
            <FormError message={errorMessage(deleteAccount.error)} />
          )}

          {user.hasPassword ? (
            <Field id="delete-password" label={t("passwordLabel")} error={errors.password}>
              {(control) => (
                <PasswordInput
                  {...control}
                  autoFocus
                  autoComplete="current-password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  disabled={deleteAccount.isPending}
                />
              )}
            </Field>
          ) : (
            <Field id="delete-confirmation" label={t("confirmationLabel")} error={errors.confirmation}>
              {(control) => (
                <Input
                  {...control}
                  autoFocus
                  type="email"
                  autoComplete="off"
                  spellCheck={false}
                  placeholder={user.email}
                  value={confirmation}
                  onChange={(event) => setConfirmation(event.target.value)}
                  disabled={deleteAccount.isPending}
                />
              )}
            </Field>
          )}

          {needsCode && (
            <Field id="delete-code" label={t("codeLabel")} description={t("codeHint")} error={errors.code}>
              {(control) => (
                <OneTimeCodeInput
                  {...control}
                  value={code}
                  onValueChange={setCode}
                  disabled={deleteAccount.isPending}
                />
              )}
            </Field>
          )}

          <DialogFooter>
            <Button type="button" variant="ghost" onClick={() => change(false)} disabled={deleteAccount.isPending}>
              {tCommon("cancel")}
            </Button>
            <Button type="submit" variant="destructive" disabled={deleteAccount.isPending}>
              {deleteAccount.isPending && <Loader2 className="animate-spin" aria-hidden="true" />}
              {deleteAccount.isPending ? t("deleting") : t("submit")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
