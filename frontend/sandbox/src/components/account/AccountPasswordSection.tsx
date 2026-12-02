'use client';

import { useTranslations } from 'next-intl';
import { PageSection } from '@/components/common/PageSection';
import { ChangePasswordFields } from '@/components/account/ChangePasswordFields';

/** 自助改密区块属性 */
export interface AccountPasswordSectionProps {
  /** 当前语言 */
  locale: string;
  /** 控制台挂载前缀 */
  base: string;
}

/** 自助改密区块，内含改密表单 */
export function AccountPasswordSection({ locale, base }: AccountPasswordSectionProps) {
  const t = useTranslations('account');

  return (
    <PageSection title={t('changePassword')} description={t('changePasswordDescription')}>
      <ChangePasswordFields locale={locale} base={base} />
    </PageSection>
  );
}
