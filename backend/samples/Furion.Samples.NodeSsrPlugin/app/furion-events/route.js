export const runtime = 'nodejs';

// 事件桥：校验通道令牌后接收宿主推送，示例只回执状态码
export async function POST(request) {
  const token = process.env.FURION_PLUGIN_TOKEN ?? '';
  const header = process.env.FURION_PLUGIN_TOKEN_HEADER ?? 'x-furion-plugin-token';
  if (!token || request.headers.get(header) !== token) {
    return new Response(null, { status: 401 });
  }

  await request.text();

  return new Response(null, { status: 204 });
}
