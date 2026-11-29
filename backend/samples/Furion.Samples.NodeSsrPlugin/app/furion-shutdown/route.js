export const runtime = 'nodejs';

// 停止钩子：校验通道令牌后先回执再退出，宿主随后终止整棵进程树兜底
export async function POST(request) {
  const token = process.env.FURION_PLUGIN_TOKEN ?? '';
  const header = process.env.FURION_PLUGIN_TOKEN_HEADER ?? 'x-furion-plugin-token';
  if (!token || request.headers.get(header) !== token) {
    return new Response(null, { status: 401 });
  }

  setTimeout(() => process.exit(0), 100);

  return new Response(null, { status: 204 });
}
