export const runtime = 'nodejs';

// 健康探针：用通道令牌对本次挑战计算 HMAC 回执，不能回显令牌
import { createHmac } from 'node:crypto';

export function GET(request) {
  const token = process.env.FURION_PLUGIN_TOKEN ?? '';
  const challengeHeader =
    process.env.FURION_PLUGIN_CHALLENGE_HEADER ?? 'x-furion-plugin-challenge';
  const responseHeader =
    process.env.FURION_PLUGIN_CHALLENGE_RESPONSE_HEADER ?? 'x-furion-plugin-challenge-response';
  const challenge = request.headers.get(challengeHeader) ?? '';
  const proof = createHmac('sha256', token).update(challenge).digest('base64');

  return new Response('ok', {
    status: 200,
    headers: {
      'content-type': 'text/plain; charset=utf-8',
      [responseHeader]: proof
    }
  });
}
