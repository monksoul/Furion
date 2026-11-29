'use client';

import { Banner } from '@astryxdesign/core/Banner';
import { useTranslations } from 'next-intl';

/** 查询视图回退提示属性。 */
export interface QueryViewNoticeProps {
  /** 主文案翻译键。 */
  titleKey: string;
  /** 说明文案翻译键。 */
  descriptionKey: string;
}

/**
 * 查询视图回退提示
 *
 * 地址里的视图无法使用、已回退到默认视图时展示；只说明事实，不阻断操作。
 *
 * @param props 主文案与说明的翻译键
 */
export function QueryViewNotice({ titleKey, descriptionKey }: QueryViewNoticeProps) {
  const t = useTranslations();
  return <Banner status="info" title={t(titleKey)} description={t(descriptionKey)} />;
}
