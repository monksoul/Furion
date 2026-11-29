'use client';

import { Check, Copy } from 'lucide-react';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Icon } from '@astryxdesign/core/Icon';
import { useClipboard } from '@astryxdesign/core/hooks';
import { useTranslations } from 'next-intl';

/** 复制按钮属性。 */
interface CopyButtonProps {
  /** 要复制的文本。 */
  text: string;
  /** 按钮可访问名。 */
  label: string;
}

/** 复制一段诊断信息，不把内容放进 URL 或日志。 */
export function CopyButton({ text, label }: CopyButtonProps) {
  const t = useTranslations('common');
  const { copy, isCopied } = useClipboard({ announce: t('copied') });
  return (
    <IconButton
      label={isCopied ? t('copied') : label}
      tooltip={label}
      variant="ghost"
      size="sm"
      icon={<Icon icon={isCopied ? Check : Copy} size="sm" />}
      onClick={() => {
        void copy(text);
      }}
    />
  );
}
