import { describe, expect, it, vi } from 'vitest';
import type { PluginRow } from '@/lib/api/schemas';
import {
  buildCommands,
  paletteIcon,
  type CommandActions,
  type CommandPermissions,
  type PaletteCommand,
} from '@/components/shell/command-palette/commands';
import {
  createCommandSource,
  orderCommands,
  RECENT_ID_PREFIX,
  searchCommands,
} from '@/components/shell/command-palette/command-source';
import {
  readRecentCommands,
  RECENT_COMMAND_LIMIT,
  rememberCommand,
  writeRecentCommands,
} from '@/components/shell/command-palette/recent';

const PLUGIN_ROWS: PluginRow[] = [
  {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'enabled',
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  },
  {
    pluginId: 'devkit',
    name: 'DevKit',
    version: '1.1.0',
    state: 'disabled',
    source: 'developer',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  },
];

const NO_PERMISSIONS: CommandPermissions = {
  pluginsView: false,
  pluginsInstall: false,
  pluginsEnable: false,
  pluginsDisable: false,
  pluginsReload: false,
  pluginsUninstall: false,
  settingsView: false,
  hostRestart: false,
  observabilityView: false,
};

function commandActions(): CommandActions {
  return {
    go: vi.fn(),
    switchLanguage: vi.fn(),
    refreshAll: vi.fn(),
    openShortcuts: vi.fn(),
  };
}

function commands(
  permissions: Partial<CommandPermissions> = {},
  selectedId: string | null = null,
  actions: CommandActions = commandActions(),
): PaletteCommand[] {
  return buildCommands({
    t: (key) => key,
    nav: (key) => 'nav:' + key,
    runtimeT: (key) => 'runtime:' + key,
    permissions: { ...NO_PERMISSIONS, ...permissions },
    plugins: PLUGIN_ROWS,
    selectedId,
    actions,
  });
}

function ids(list: PaletteCommand[]): string[] {
  return list.map((command) => command.id);
}

describe('命令构建', () => {
  it('没有插件权限时不出现插件导航、查看与插件动作', () => {
    const list = commands();
    expect(ids(list)).toContain('go-overview');
    expect(ids(list)).not.toContain('go-plugins');
    expect(ids(list).some((id) => id.startsWith('plugin:'))).toBe(false);
    expect(ids(list).some((id) => id.startsWith('plugin-action:'))).toBe(false);
  });

  it('按权限出现运行、观测、安装与重启入口', () => {
    const list = commands({
      settingsView: true,
      observabilityView: true,
      pluginsInstall: true,
      hostRestart: true,
      pluginsView: true,
    });
    expect(ids(list)).toEqual(
      expect.arrayContaining(['go-runtime', 'go-observe', 'install-plugin', 'restart-host', 'go-plugins']),
    );
  });

  it('查看组列出插件，副标题带标识与版本', () => {
    const list = commands({ pluginsView: true });
    const inspect = list.find((command) => command.id === 'plugin:demo');
    expect(inspect?.label).toBe('Demo');
    expect(inspect?.auxiliaryData?.description).toBe('demo · 1.0.0');
    expect(inspect?.auxiliaryData?.keywords).toEqual(['demo', '1.0.0']);
  });

  it('插件动作只对已安装且当前选中的插件出现', () => {
    const developer = commands({ pluginsView: true, pluginsEnable: true, pluginsUninstall: true }, 'devkit');
    expect(ids(developer).some((id) => id.startsWith('plugin-action:'))).toBe(false);

    const installed = commands(
      { pluginsView: true, pluginsEnable: true, pluginsDisable: true, pluginsUninstall: true },
      'demo',
    );
    expect(ids(installed)).toEqual(
      expect.arrayContaining(['plugin-action:disable:demo', 'plugin-action:uninstall:demo']),
    );
    expect(ids(installed)).not.toContain('plugin-action:enable:demo');
    expect(ids(installed)).not.toContain('plugin-action:reload:demo');
  });

  it('动作命令只打开确认或任务页面，不直接改状态', () => {
    const actions = commandActions();
    const list = commands(
      { pluginsView: true, pluginsDisable: true, pluginsInstall: true, hostRestart: true },
      'demo',
      actions,
    );
    list.find((command) => command.id === 'plugin-action:disable:demo')?.auxiliaryData?.run();
    expect(actions.go).toHaveBeenLastCalledWith('plugins?view=detail&id=demo&action=disable');
    list.find((command) => command.id === 'install-plugin')?.auxiliaryData?.run();
    expect(actions.go).toHaveBeenLastCalledWith('plugins?view=install');
    list.find((command) => command.id === 'restart-host')?.auxiliaryData?.run();
    expect(actions.go).toHaveBeenLastCalledWith('runtime?view=host&action=restart');
  });

  it('本地动作通过回调执行，不经过跳转', () => {
    const actions = commandActions();
    const list = commands({}, null, actions);
    list.find((command) => command.id === 'refresh-data')?.auxiliaryData?.run();
    list.find((command) => command.id === 'shortcuts')?.auxiliaryData?.run();
    expect(actions.refreshAll).toHaveBeenCalledTimes(1);
    expect(actions.openShortcuts).toHaveBeenCalledTimes(1);
    expect(actions.go).not.toHaveBeenCalled();
  });

  it('图标类型映射到不同图标', () => {
    expect(paletteIcon('navigate')).not.toBe(paletteIcon('inspect'));
    expect(paletteIcon('act')).not.toBe(paletteIcon('help'));
    expect(paletteIcon('help')).not.toBe(paletteIcon('navigate'));
  });
});

describe('命令排序与搜索源', () => {
  it('最近使用优先，其余按分组再按名称', () => {
    const list = commands({ settingsView: true });
    const ordered = orderCommands(list, ['shortcuts', 'go-runtime'], ['navigate', 'inspect', 'act', 'help']);
    expect(ordered[0]?.id).toBe('shortcuts');
    expect(ordered[1]?.id).toBe('go-runtime');
    const rest = ordered.slice(2);
    expect(rest[0]?.auxiliaryData?.group).toBe('navigate');
  });

  it('搜索匹配名称、副标题与关键词', () => {
    const list = commands({ pluginsView: true, hostRestart: true });
    const ordered = orderCommands(list, [], ['navigate', 'inspect', 'act', 'help']);
    expect(searchCommands(ordered, 'DEMO').map((command) => command.id)).toContain('plugin:demo');
    expect(searchCommands(ordered, 'restart').map((command) => command.id)).toContain('restart-host');
    expect(searchCommands(ordered, 'language').map((command) => command.id)).toContain('switch-language');
    expect(searchCommands(ordered, 'theme').map((command) => command.id)).not.toContain('toggle-theme');
    expect(searchCommands(ordered, '没有任何匹配')).toHaveLength(0);
  });

  it('初始列表把最近使用条目提到最前并归入最近分组', () => {
    const list = commands({ settingsView: true });
    const ordered = orderCommands(list, ['shortcuts', 'go-runtime'], ['navigate', 'inspect', 'act', 'help']);
    const commandById = new Map(list.map((command) => [command.id, command]));
    const source = createCommandSource({
      ordered,
      commandById,
      recent: ['shortcuts', 'go-runtime'],
      recentGroup: 'recent',
    });
    const bootstrapped = source.bootstrap() as PaletteCommand[];
    expect(bootstrapped[0]?.id).toBe(RECENT_ID_PREFIX + 'shortcuts');
    expect(bootstrapped[0]?.auxiliaryData?.group).toBe('recent');
    expect(bootstrapped.filter((command) => command.id === 'shortcuts')).toHaveLength(0);
  });

  it('最近记录去重、截断并持久化', () => {
    expect(rememberCommand(['a', 'b'], 'b')).toEqual(['b', 'a']);
    expect(rememberCommand([], 'x')).toEqual(['x']);
    const many = Array.from({ length: RECENT_COMMAND_LIMIT + 2 }, (_, index) => 'id-' + index);
    expect(rememberCommand(many, 'id-9')).toHaveLength(RECENT_COMMAND_LIMIT);

    writeRecentCommands(['one', 'two']);
    expect(readRecentCommands()).toEqual(['one', 'two']);
    window.localStorage.setItem('furion.sandbox.recent-commands', 'not-json');
    expect(readRecentCommands()).toEqual([]);
  });
});
