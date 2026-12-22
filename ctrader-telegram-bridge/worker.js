const JSON_HEADERS = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store" };

function json(data, status = 200) {
  return new Response(JSON.stringify(data, null, 2), { status, headers: JSON_HEADERS });
}

function constantTimeEqual(a, b) {
  if (typeof a !== "string" || typeof b !== "string" || a.length !== b.length) return false;
  let out = 0;
  for (let i = 0; i < a.length; i++) out |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return out === 0;
}

function authorized(request, env) {
  const value = request.headers.get("authorization") || "";
  return !!env.BRIDGE_API_SECRET && constantTimeEqual(value, `Bearer ${env.BRIDGE_API_SECRET}`);
}

async function telegram(env, method, payload) {
  if (!env.TELEGRAM_BOT_TOKEN) throw new Error("TELEGRAM_BOT_TOKEN is not configured");
  const response = await fetch(`https://api.telegram.org/bot${env.TELEGRAM_BOT_TOKEN}/${method}`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(payload)
  });
  const data = await response.json();
  if (!response.ok || !data.ok) throw new Error(data.description || `Telegram API HTTP ${response.status}`);
  return data.result;
}

async function sendMessage(env, chatId, text) {
  return telegram(env, "sendMessage", { chat_id: chatId, text, disable_web_page_preview: true });
}

async function notifyOwner(env, text) {
  const chatId = env.TELEGRAM_CHAT_ID || await env.BRIDGE_STATE.get("telegram:owner_chat_id");
  if (!chatId) throw new Error("Telegram owner chat is not registered; send /start to the bot first");
  return sendMessage(env, chatId, text);
}

async function handleTelegramUpdate(request, env) {
  if (!env.TELEGRAM_WEBHOOK_SECRET ||
      !constantTimeEqual(request.headers.get("x-telegram-bot-api-secret-token") || "", env.TELEGRAM_WEBHOOK_SECRET)) {
    return new Response("Unauthorized", { status: 401 });
  }

  const update = await request.json();
  const message = update.message || update.edited_message;
  if (!message?.chat?.id || typeof message.text !== "string") return json({ ok: true, ignored: true });

  const chatId = String(message.chat.id);
  const text = message.text.trim();
  const command = text.split(/\s+/, 1)[0].split("@")[0].toLowerCase();

  // Bind the bot to the configured owner chat on first /start. Never accept commands from other chats.
  if (command === "/start") {
    if (!env.TELEGRAM_CHAT_ID) {
      await env.BRIDGE_STATE.put("telegram:owner_chat_id", chatId);
      await sendMessage(env, chatId, "Goldfinch bridge is online. This chat is registered for setup. Use /help to see commands.");
      return json({ ok: true });
    }
  }

  const ownerChatId = env.TELEGRAM_CHAT_ID || await env.BRIDGE_STATE.get("telegram:owner_chat_id");
  if (!ownerChatId || chatId !== ownerChatId) return json({ ok: true, ignored: true });

  if (command === "/help") {
    await sendMessage(env, chatId,
      "Goldfinch Telegram Bridge\n\n/status — bridge and cTrader authorization status\n/ping — test Telegram delivery\n/help — show commands\n\nTrading commands are disabled until the cTrader Open API connection is approved and tested.");
  } else if (command === "/ping") {
    await sendMessage(env, chatId, "Goldfinch Telegram connection: OK. Cloudflare bridge is responding.");
  } else if (command === "/status") {
    const tokens = await env.BRIDGE_STATE.get("ctrader:tokens", "json");
    const status = tokens ? "cTrader OAuth token is stored; account data connection is not yet activated." :
      "Telegram bridge is online. cTrader connection is waiting for Spotware application approval and OAuth authorization.";
    await sendMessage(env, chatId, `Goldfinch status\nBridge: ONLINE\nTelegram: CONNECTED\ncTrader: ${status}\nTrading controls: DISABLED`);
  } else {
    await sendMessage(env, chatId, "Unknown command. Send /help.");
  }
  return json({ ok: true });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    if (request.method === "GET" && url.pathname === "/health") {
      return json({
        service: "Goldfinch cTrader Telegram Bridge",
        status: "online",
        telegramConfigured: !!env.TELEGRAM_BOT_TOKEN && !!env.TELEGRAM_WEBHOOK_SECRET,
        ctraderAppConfigured: !!env.CTRADER_CLIENT_ID && !!env.CTRADER_CLIENT_SECRET,
        ctraderOAuthStored: !!(await env.BRIDGE_STATE.get("ctrader:tokens")),
        ctraderAccountStream: "not activated",
        tradingControls: "disabled"
      });
    }

    if (request.method === "POST" && url.pathname === "/telegram/webhook") {
      try { return await handleTelegramUpdate(request, env); }
      catch (error) { return json({ ok: false, error: error.message }, 500); }
    }

    if (request.method === "POST" && url.pathname === "/telegram/set-webhook") {
      if (!authorized(request, env)) return new Response("Unauthorized", { status: 401 });
      if (!env.TELEGRAM_WEBHOOK_SECRET) return json({ error: "TELEGRAM_WEBHOOK_SECRET is not configured" }, 503);
      const webhookUrl = `${url.origin}/telegram/webhook`;
      const result = await telegram(env, "setWebhook", {
        url: webhookUrl,
        secret_token: env.TELEGRAM_WEBHOOK_SECRET,
        allowed_updates: ["message"],
        drop_pending_updates: true
      });
      return json({ ok: true, webhookUrl, telegramResult: result });
    }

    if (request.method === "POST" && url.pathname === "/notify") {
      if (!authorized(request, env)) return new Response("Unauthorized", { status: 401 });
      const body = await request.json();
      if (typeof body.text !== "string" || !body.text.trim()) return json({ error: "text is required" }, 400);
      await notifyOwner(env, body.text.trim().slice(0, 3900));
      return json({ ok: true, delivered: true });
    }

    if (request.method === "GET" && url.pathname === "/ctrader/oauth/start") {
      if (!env.CTRADER_CLIENT_ID || !env.CTRADER_CLIENT_SECRET) return json({ error: "cTrader application credentials are not configured" }, 503);
      const redirectUri = `${url.origin}/ctrader/oauth/callback`;
      const state = crypto.randomUUID();
      await env.BRIDGE_STATE.put(`oauth:state:${state}`, redirectUri, { expirationTtl: 600 });
      const target = new URL("https://id.ctrader.com/my/settings/openapi/grantingaccess/");
      target.searchParams.set("client_id", env.CTRADER_CLIENT_ID);
      target.searchParams.set("redirect_uri", redirectUri);
      target.searchParams.set("scope", "accounts");
      target.searchParams.set("product", "web");
      target.searchParams.set("state", state);
      return Response.redirect(target.toString(), 302);
    }

    if (request.method === "GET" && url.pathname === "/ctrader/oauth/callback") {
      const code = url.searchParams.get("code");
      const state = url.searchParams.get("state");
      if (!code || !state) return json({ error: "Missing OAuth code or state" }, 400);
      const redirectUri = await env.BRIDGE_STATE.get(`oauth:state:${state}`);
      if (!redirectUri) return json({ error: "OAuth state expired or invalid. Restart authorization." }, 400);
      await env.BRIDGE_STATE.delete(`oauth:state:${state}`);

      const tokenUrl = new URL("https://openapi.ctrader.com/apps/token");
      tokenUrl.searchParams.set("grant_type", "authorization_code");
      tokenUrl.searchParams.set("code", code);
      tokenUrl.searchParams.set("redirect_uri", redirectUri);
      tokenUrl.searchParams.set("client_id", env.CTRADER_CLIENT_ID);
      tokenUrl.searchParams.set("client_secret", env.CTRADER_CLIENT_SECRET);
      const response = await fetch(tokenUrl.toString(), { headers: { accept: "application/json" } });
      const tokenData = await response.json();
      if (!response.ok || !tokenData.accessToken || !tokenData.refreshToken) {
        return json({ error: "cTrader token exchange failed", details: tokenData.errorDescription || tokenData.error || response.status }, 502);
      }
      await env.BRIDGE_STATE.put("ctrader:tokens", JSON.stringify({
        accessToken: tokenData.accessToken,
        refreshToken: tokenData.refreshToken,
        expiresAt: Date.now() + Number(tokenData.expiresIn || 0) * 1000,
        savedAt: Date.now()
      }));
      if (env.TELEGRAM_BOT_TOKEN && (env.TELEGRAM_CHAT_ID || await env.BRIDGE_STATE.get("telegram:owner_chat_id"))) {
        await notifyOwner(env, "Goldfinch: cTrader OAuth authorization succeeded. Account data connection is the next activation step.");
      }
      return new Response("cTrader authorization succeeded. You can close this page and return to Telegram.", {
        headers: { "content-type": "text/plain; charset=utf-8", "cache-control": "no-store" }
      });
    }

    return json({ service: "Goldfinch cTrader Telegram Bridge", routes: ["/health", "/telegram/webhook", "/telegram/set-webhook", "/notify", "/ctrader/oauth/start"] }, 404);
  }
};
