import { describe, expect, it } from 'vitest';
import {
  frontendScriptItemIssue,
  frontendScriptListIssue,
  frontendScriptTitleIssue,
  moveFrontendScript,
  normalizeFrontendScripts,
  serializeFrontendScripts,
} from '@/lib/frontend-scripts';
import type { FrontendScriptItem } from '@/lib/api/schemas';

function item(content: string, target: string | null = null, title: string | null = null): FrontendScriptItem {
  return { title, targetPluginId: target, placement: 'head', content };
}

describe('前端脚本注入草稿规则', () => {
  it('空白内容与超长内容判为非法', () => {
    expect(frontendScriptItemIssue(item('   '))).toBe('empty');
    expect(frontendScriptItemIssue(item('<script>' + 'a'.repeat(16384) + '</script>'))).toBe('tooLong');
    expect(frontendScriptItemIssue(item('<script>x()</script>'))).toBeNull();
  });

  it('条数与合计长度超限判为非法', () => {
    const many = Array.from({ length: 33 }, () => item('<script>x()</script>'));
    expect(frontendScriptListIssue(many)).toBe('tooMany');
    const large = [item('a'.repeat(40000)), item('b'.repeat(30000))];
    expect(frontendScriptListIssue(large)).toBe('totalTooLong');
    expect(frontendScriptListIssue([item('<script>x()</script>')])).toBeNull();
  });

  it('标题超过长度上限判为非法', () => {
    expect(frontendScriptTitleIssue(item('<script>x()</script>', null, 'a'.repeat(129)))).toBe('tooLong');
    expect(frontendScriptTitleIssue(item('<script>x()</script>', null, 'a'.repeat(128)))).toBeNull();
    expect(frontendScriptTitleIssue(item('<script>x()</script>'))).toBeNull();
  });

  it('移动条目保持其余顺序并忽略越界移动', () => {
    const items = [item('a'), item('b'), item('c')];
    expect(moveFrontendScript(items, 0, 1).map((entry) => entry.content)).toEqual(['b', 'a', 'c']);
    expect(moveFrontendScript(items, 2, 1).map((entry) => entry.content)).toEqual(['a', 'b', 'c']);
  });

  it('序列化与提交规范化保持空目标为 null', () => {
    const items = [item('<script>a()</script>', 'demo', ' 统计 '), item('<script>b()</script>', '', '  ')];
    expect(serializeFrontendScripts(items)).toContain('"targetPluginId":""');
    expect(normalizeFrontendScripts(items)[1]?.targetPluginId).toBeNull();
    expect(normalizeFrontendScripts(items)[0]?.targetPluginId).toBe('demo');
    expect(normalizeFrontendScripts(items)[0]?.title).toBe('统计');
    expect(normalizeFrontendScripts(items)[1]?.title).toBeNull();
  });
});
