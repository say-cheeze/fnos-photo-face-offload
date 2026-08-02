import crypto from "node:crypto";
import fs from "node:fs";
import { signAuthx, photoApiKey } from "../signer.local.mjs";

const host = process.env.FNOS_HOST ?? process.argv[2];
const port = Number(process.env.FNOS_PORT ?? process.argv[3] ?? 5666);
const username = process.env.FNOS_USER ?? process.argv[4];
const password = process.env.FNOS_PASSWORD ?? process.argv[5];
const outPath = process.argv[6] ?? "data/fnos_photos_all.jsonl";
const maxDays = Number(process.argv[7] ?? 0);
const maxPhotos = Number(process.argv[8] ?? 0);

if (!host || !username || !password) {
  throw new Error(
    "Usage: node scripts/fnos_photo_export.template.mjs <host> <port> <user> <password> [out.jsonl] [maxDays] [maxPhotos]",
  );
}

function randomText(length) {
  const chars = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
  const bytes = crypto.randomBytes(length);
  return Array.from(bytes, (b) => chars[b % chars.length]).join("");
}

class FnosWs {
  constructor() {
    this.socket = new WebSocket(`ws://${host}:${port}/websocket?type=main`);
    this.opened = new Promise((resolve, reject) => {
      this.socket.addEventListener("open", resolve, { once: true });
      this.socket.addEventListener("error", () => reject(new Error("WebSocket error")), { once: true });
    });
  }

  async request(message) {
    await this.opened;
    return new Promise((resolve, reject) => {
      const onMessage = (event) => {
        clearTimeout(timer);
        this.socket.removeEventListener("message", onMessage);
        resolve(JSON.parse(String(event.data)));
      };
      const timer = setTimeout(() => {
        this.socket.removeEventListener("message", onMessage);
        reject(new Error("WebSocket timeout"));
      }, 15000);

      this.socket.addEventListener("message", onMessage);
      this.socket.send(message);
    });
  }

  close() {
    this.socket.close();
  }
}

function aesEncrypt(key, iv, text) {
  const cipher = crypto.createCipheriv("aes-256-cbc", key, iv);
  return Buffer.concat([cipher.update(text, "utf8"), cipher.final()]).toString("base64");
}

async function login() {
  const ws = new FnosWs();
  const rsaResp = await ws.request(JSON.stringify({ req: "util.crypto.getRSAPub", reqid: "export-rsa" }));
  const aesKeyText = randomText(32);
  const aesKey = Buffer.from(aesKeyText, "utf8");
  const iv = crypto.randomBytes(16);
  const loginReq = {
    reqid: "export-login",
    req: "user.login",
    user: username,
    password,
    stay: 2,
    deviceType: "Browser",
    deviceName: "fnos-photo-face-offload",
    did: randomText(32),
    si: rsaResp.si,
  };
  const encrypted = {
    req: "encrypted",
    iv: iv.toString("base64"),
    rsa: crypto.publicEncrypt(
      { key: rsaResp.pub, padding: crypto.constants.RSA_PKCS1_PADDING },
      Buffer.from(aesKeyText),
    ).toString("base64"),
    aes: aesEncrypt(aesKey, iv, JSON.stringify(loginReq)),
  };
  const loginResp = await ws.request(JSON.stringify(encrypted));
  ws.close();
  if (!loginResp.token) throw new Error(`Login failed: ${JSON.stringify(loginResp)}`);
  return loginResp.token;
}

async function pFetch(path, { token, method = "GET", body, params } = {}) {
  const cleanParams = params
    ? Object.fromEntries(Object.entries(params).filter(([, value]) => value !== undefined && value !== null))
    : undefined;
  const query = cleanParams ? `?${new URLSearchParams(cleanParams).toString()}` : "";
  const headers = { AccessToken: token };
  const signInput = {
    method,
    url: path,
    ...(body ? { data: body } : {}),
    ...(cleanParams ? { params: cleanParams } : {}),
  };
  headers.authx = signAuthx(signInput, photoApiKey());
  if (body) headers["Content-Type"] = "application/json";
  const res = await fetch(`http://${host}:${port}${path}${query}`, {
    method,
    headers,
    body: body ? JSON.stringify(body) : undefined,
  });
  const json = await res.json();
  if (json.code !== 0) throw new Error(`${path} failed: ${JSON.stringify(json)}`);
  return json.data;
}

function dayBounds(item) {
  const year = String(item.year);
  const month = String(item.month).padStart(2, "0");
  const day = String(item.day).padStart(2, "0");
  return {
    start_time: `${year}:${month}:${day} 00:00:00`,
    end_time: `${year}:${month}:${day} 23:59:59`,
  };
}

function toSmbPath(filePath) {
  const prefix = process.env.FNOS_PHOTOS_PREFIX ?? "/vol1/USER_ID/Photos/";
  const share = process.env.FNOS_SMB_SHARE ?? "Photos";
  if (!filePath?.startsWith(prefix)) return "";
  return `\\\\${host}\\${share}\\${filePath.slice(prefix.length).replaceAll("/", "\\")}`;
}

fs.mkdirSync(new URL("../data/", import.meta.url), { recursive: true });

const token = await login();
const timeline = await pFetch("/p/api/v1/gallery/timeline", { token });
const days = (timeline.list ?? []).filter((item) => item.itemCount > 0);
const selectedDays = maxDays > 0 ? days.slice(0, maxDays) : days;
const out = fs.createWriteStream(outPath, { encoding: "utf8" });
let count = 0;

for (const day of selectedDays) {
  if (maxPhotos > 0 && count >= maxPhotos) break;
  const data = await pFetch("/p/api/v1/gallery/getList", {
    token,
    params: {
      ...dayBounds(day),
      offset: 0,
      limit: maxPhotos > 0 ? Math.min(day.itemCount, maxPhotos - count) : day.itemCount,
    },
  });
  for (const item of data.list ?? []) {
    if (maxPhotos > 0 && count >= maxPhotos) break;
    if (item.category !== "photo") continue;
    out.write(`${JSON.stringify({
      id: item.id,
      photoUUID: item.photoUUID,
      dateTime: item.dateTime,
      fileName: item.fileName,
      fileType: item.fileType,
      filePath: item.filePath,
      smbPath: toSmbPath(item.filePath),
      width: item.width,
      height: item.height,
      thumbnail: item.additional?.thumbnail ?? null,
    })}\n`);
    count += 1;
  }
  console.error(`exported ${count} photos through ${day.year}-${day.month}-${day.day}`);
}

out.end();
console.log(JSON.stringify({ outPath, days: selectedDays.length, photos: count }, null, 2));
