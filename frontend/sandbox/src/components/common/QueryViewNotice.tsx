'use client';

import { Banner } from '@astryxdesign/core/Banner';
import { useTranslations } from 'next-intl';

/** 查询视图回退提示属性 */
export interface QueryViewNoticeProps {
  /** 主文案翻译键 */
  titleKey: string;
  /** 描述文案翻译键 */
  descriptionKey: string;
}

/** 查询视图回退提示 */
export function QueryViewNotice({ titleKey, descriptionKey }: QueryViewNoticeProps) {
  const t = useTranslations();
  return <Banner status="info" title={t(titleKey)} description={t(descriptionKey)} />;
}
