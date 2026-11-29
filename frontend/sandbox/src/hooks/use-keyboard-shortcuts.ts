'use client';

import { useEffect, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { consoleHref } from '@/lib/api/base';
import type { AppLocale, Workspace } from '@/lib/constants';
import { useAdminBase } from '@/lib/location';
import { hasFocusSearchTarget, FOCUS_SEARCH_EVENT } from '@/hooks/use-focus-search';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';

/** 按下 G 之后等待第二个键的时间。 */
const CHORD_TIMEOUT_MS = 1200;

/**
 * 事件目标是否是可输入控件。
 *
 * @param target 键盘事件目标
 * @returns 输入框、文本域、下拉框或可编辑区域内为 true
 */
function isEditable(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  const tag = target.tagName.toLowerCase();
  return tag === 'input' || tag === 'textarea' || tag === 'select' || target.isContentEditable;
}

/**
 * 当前是否有打开的对话框或抽屉。
 *
 * @returns 有打开的 dialog 元素时为 true
 */
function hasOpenDialog(): boolean {
  return document.querySelector('dialog[open]') !== null;
}

/** 快捷键属性。 */
interface ShortcutOptions {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 全局控制台快捷键
 *
 * 支持 Ctrl/Cmd+K、`/`、`?` 与 G 后接 O/P/R/E。
 * 输入控件、脚本编辑器与已打开的 Dialog 内一律不响应，按键交还给控件本身。
 * Esc 不在这里处理：Astryx 的层栈只关闭最上层覆盖层，并把焦点还给触发元素。
 *
 * @param props.locale 当前语言
 */
export function useKeyboardShortcuts({ locale }: ShortcutOptions): void {
  const router = useRouter();
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const chordUntil = useRef(0);

  useEffect(() => {
    /**
     * 按能力跳转到工作区。
     *
     * @param workspace 工作区标识
     * @returns 已发起跳转时为 true
     */
    const navigate = (workspace: Workspace): boolean => {
      if (workspace === 'plugins' && account?.capabilities.pluginsView !== true) return false;
      if (workspace === 'runtime' && account?.capabilities.settingsView !== true && account?.capabilities.hostRestart !== true) return false;
      if (workspace === 'observe' && account?.capabilities.observabilityView !== true) return false;
      router.push(consoleHref(base, locale, workspace));
      return true;
    };

    const onKeyDown = (event: KeyboardEvent): void => {
      if (event.defaultPrevented || event.isComposing) return;
      const ui = useUi.getState();
      const key = event.key;
      const isMod = event.ctrlKey || event.metaKey;
      const mustNotHijack = isEditable(event.target) || hasOpenDialog();

      if (isMod && key.toLowerCase() === 'k') {
        if (mustNotHijack) return;
        event.preventDefault();
        ui.setPaletteOpen(!ui.paletteOpen);
        return;
      }

      if (mustNotHijack || event.ctrlKey || event.metaKey || event.altKey) return;

      if (key === '/') {
        event.preventDefault();
        // 当前页没有搜索或筛选控件时，`/` 回退到命令面板。
        if (hasFocusSearchTarget()) {
          window.dispatchEvent(new Event(FOCUS_SEARCH_EVENT));
        } else {
          ui.setPaletteOpen(true);
        }
        return;
      }

      if (key === '?') {
        event.preventDefault();
        ui.setShortcutsOpen(true);
        return;
      }

      if (key.toLowerCase() === 'g') {
        chordUntil.current = Date.now() + CHORD_TIMEOUT_MS;
        return;
      }

      if (Date.now() < chordUntil.current) {
        chordUntil.current = 0;
        const workspace =
          key.toLowerCase() === 'o' ? 'overview' :
          key.toLowerCase() === 'p' ? 'plugins' :
          key.toLowerCase() === 'r' ? 'runtime' :
          key.toLowerCase() === 'e' ? 'observe' : null;
        if (workspace !== null && navigate(workspace)) event.preventDefault();
      }
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [account, base, locale, router]);
}
