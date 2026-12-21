import readline from "node:readline";
import { TikTokLiveClient, EventType, GiftStreakTracker } from "piratetok-live-js";

let client = null;
let streakTracker = new GiftStreakTracker();
let activeUsername = null;

function emit(obj) {
  process.stdout.write(JSON.stringify(obj) + "\n");
}

function getUserDisplay(data) {
  const u = data?.user;
  return {
    user: u?.nickname || u?.uniqueId || "Viewer",
    uniqueId: u?.uniqueId || "",
    isMod: Boolean(u?.userAttr?.isAdmin || u?.isModerator),
    isFollower: Number(u?.followInfo?.followStatus ?? 0) > 0,
  };
}

async function disconnectCurrent() {
  if (client) {
    try {
      client.disconnect();
    } catch {
      // Ignore disconnect errors during cleanup
    }
    client = null;
  }
  streakTracker.reset();
  activeUsername = null;
}

async function connectToUser(username) {
  const clean = String(username || "").trim().replace(/^@/, "");
  if (!clean) {
    emit({ type: "status", state: "error", message: "Username cannot be empty." });
    return;
  }

  await disconnectCurrent();
  activeUsername = clean;
  emit({ type: "status", state: "connecting", username: clean });

  const nextClient = new TikTokLiveClient(clean).language("es");
  client = nextClient;

  nextClient.on(EventType.connected, () => {
    if (client !== nextClient) return;
    emit({ type: "status", state: "connected", username: clean });
  });

  nextClient.on(EventType.reconnecting, (info) => {
    if (client !== nextClient) return;
    emit({ type: "status", state: "reconnecting", username: clean, info });
  });

  nextClient.on(EventType.disconnected, (info) => {
    if (client !== nextClient) return;
    emit({ type: "status", state: "disconnected", username: clean, info });
  });

  nextClient.on("error", (err) => {
    if (client !== nextClient) return;
    emit({
      type: "status",
      state: "error",
      username: clean,
      message: err?.message || String(err),
    });
  });

  nextClient.on(EventType.chat, (data) => {
    if (client !== nextClient) return;
    const u = getUserDisplay(data);
    emit({
      type: "chat",
      ...u,
      comment: String(data?.content ?? ""),
    });
  });

  nextClient.on(EventType.gift, (data) => {
    if (client !== nextClient) return;
    const u = getUserDisplay(data);
    const giftObj = data?.gift ?? {};
    const giftId = Number(data?.giftId ?? giftObj?.id ?? 0);
    const giftName = String(giftObj?.name || `Gift #${giftId}`);
    const diamonds = Number(giftObj?.diamondCount ?? 0);
    const repeatCount = Math.max(1, Number(data?.repeatCount ?? 1));
    const isCombo = Boolean(data?.isCombo);
    const isStreakOver = Boolean(data?.isStreakOver);

    let deltaCount = repeatCount;
    let deltaDiamonds = diamonds * repeatCount;
    let isFinal = !isCombo || isStreakOver;

    try {
      const streak = streakTracker.process(data ?? {});
      if (streak) {
        deltaCount = Number(streak.eventGiftCount ?? deltaCount);
        deltaDiamonds = Number(streak.eventDiamondCount ?? deltaDiamonds);
        isFinal = Boolean(streak.isFinal);
      }
    } catch {
      // Fallback to raw event counts if streak tracker encounters unexpected shape
    }

    emit({
      type: "gift",
      ...u,
      giftId,
      giftName,
      diamonds,
      repeatCount,
      isCombo,
      isFinal,
      deltaCount,
      deltaDiamonds,
    });
  });

  nextClient.on(EventType.like, (data) => {
    if (client !== nextClient) return;
    const u = getUserDisplay(data);
    emit({
      type: "like",
      ...u,
      count: Number(data?.count ?? 1),
      total: Number(data?.total ?? 0),
    });
  });

  nextClient.on(EventType.follow, (data) => {
    if (client !== nextClient) return;
    emit({ type: "follow", ...getUserDisplay(data) });
  });

  nextClient.on(EventType.share, (data) => {
    if (client !== nextClient) return;
    emit({ type: "share", ...getUserDisplay(data) });
  });

  nextClient.on(EventType.roomUserSeq, (data) => {
    if (client !== nextClient) return;
    const rawCount = data?.viewerCount;
    if (typeof rawCount !== "number" && (typeof rawCount !== "string" || !/^\d+$/.test(rawCount))) return;
    const viewers = Number(rawCount);
    if (Number.isSafeInteger(viewers) && viewers >= 0) emit({ type: "roomUserSeq", viewers });
  });

  nextClient.on(EventType.liveEnded, () => {
    if (client !== nextClient) return;
    emit({ type: "status", state: "disconnected", username: clean, message: "Live ended" });
  });

  try {
    const roomId = await nextClient.connect();
    if (client !== nextClient) return;
    emit({ type: "status", state: "connected", username: clean, roomId: String(roomId ?? "") });
  } catch (err) {
    if (client !== nextClient) return;
    emit({
      type: "status",
      state: "error",
      username: clean,
      message: err?.message || String(err),
    });
  }
}

const rl = readline.createInterface({
  input: process.stdin,
  crlfDelay: Infinity,
});

rl.on("line", async (line) => {
  const trimmed = line.trim();
  if (!trimmed) return;
  try {
    const msg = JSON.parse(trimmed);
    switch (msg.cmd) {
      case "connect":
        await connectToUser(msg.username);
        break;
      case "disconnect":
        await disconnectCurrent();
        emit({ type: "status", state: "disconnected" });
        break;
      case "ping":
        emit({ type: "pong", ts: Date.now(), username: activeUsername });
        break;
      case "exit":
        await disconnectCurrent();
        process.exit(0);
        break;
      default:
        emit({ type: "status", state: "error", message: `Unknown cmd: ${msg.cmd}` });
    }
  } catch (err) {
    emit({ type: "status", state: "error", message: err?.message || String(err) });
  }
});

rl.on("close", async () => {
  await disconnectCurrent();
  process.exit(0);
});

emit({ type: "ready" });
