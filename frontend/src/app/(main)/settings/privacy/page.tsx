import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { Container } from "@/components/shared/container";
import { PageHeader } from "@/components/shared/page-header";
import { Breadcrumbs } from "@/components/ui/breadcrumb";
import { PrivacyData } from "@/features/users/components/privacy-data";

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("settings.privacy");
  return { title: t("title") };
}

export default async function PrivacyPage() {
  const t = await getTranslations("settings");

  return (
    <Container className="grid max-w-3xl gap-8">
      <div className="grid gap-3">
        <Breadcrumbs items={[{ label: t("title"), href: "/settings" }, { label: t("privacy.title") }]} />
        <PageHeader title={t("privacy.title")} />
      </div>
      <PrivacyData />
    </Container>
  );
}
