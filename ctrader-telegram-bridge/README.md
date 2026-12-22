# Goldfinch cTrader Telegram Bridge

Cloudflare Worker scaffold for Telegram notifications and cTrader OAuth. It is intentionally separate from `goldfinch-engine-worker` and does not change the existing Deriv worker or cTrader `.algo` bot.

## Current behavior

- `GET /health`: health and configuration status.
- `POST /telegram/webhook`: Telegram webhook with Telegram's secret-token header validation.
- `POST /telegram/set-webhook`: register the webhook with Telegram (requires bridge bearer secret).
- `POST /notify`: authenticated internal notification endpoint.
- `GET /ctrader/oauth/start`: begins cTrader OAuth using the read-only `accounts` scope.
- `GET /ctrader/oauth/callback`: exchanges the authorization code and stores access/refresh tokens in Workers KV.

## Deliberate limitations

This first deployment is a secure Telegram transport and OAuth foundation. It does **not** yet query cTrader account balances/positions, receive execution events, or place/close trades. Those functions require the approved cTrader Open API application and a tested Open API session. Telegram trade commands remain disabled.

The cTrader application was reported as `Submitted`; Spotware's approval is still a prerequisite for using the app credentials. The OAuth redirect URI must be added to the cTrader app after approval:

`https://<worker-host>/ctrader/oauth/callback`

## Cloudflare bindings and secrets

KV binding:
- `BRIDGE_STATE` → namespace `goldfinch-ctrader-bridge-state`

Secrets to add in the Cloudflare Worker settings:
- `TELEGRAM_BOT_TOKEN`
- `TELEGRAM_WEBHOOK_SECRET` (1–256 chars; Telegram webhook secret token format)
- `BRIDGE_API_SECRET`
- `CTRADER_CLIENT_ID`
- `CTRADER_CLIENT_SECRET`

Optional plain-text variable:
- `TELEGRAM_CHAT_ID` (if omitted, first private chat to send `/start` is registered in KV)

Never commit bot tokens, cTrader secrets, or OAuth tokens to GitHub or send them in chat.

## Initial setup

1. Add the secrets above in Cloudflare.
2. Open `/health` and confirm the service is online.
3. Send `/start` to the Telegram bot.
4. Call `POST /telegram/set-webhook` with `Authorization: Bearer <BRIDGE_API_SECRET>`.
5. After Spotware approves the app and you add the redirect URI, open `/ctrader/oauth/start` and authorize the demo account.

