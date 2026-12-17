function sendJson(res, status, data) {
  res.statusCode = status;
  res.setHeader("Access-Control-Allow-Origin", "*");
  res.setHeader("Access-Control-Allow-Methods", "POST, OPTIONS");
  res.setHeader("Access-Control-Allow-Headers", "Content-Type");
  res.setHeader("Cache-Control", "no-store");
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.end(JSON.stringify(data));
}

function readBody(req) {
  if (req.body && typeof req.body === "object") return Promise.resolve(req.body);
  if (typeof req.body === "string") {
    try { return Promise.resolve(JSON.parse(req.body)); } catch (e) { return Promise.resolve({}); }
  }
  return new Promise((resolve) => {
    let raw = "";
    req.on("data", (chunk) => {
      if (raw.length < 32768) raw += chunk.toString("utf8");
    });
    req.on("end", () => {
      try { resolve(raw ? JSON.parse(raw) : {}); } catch (e) { resolve({}); }
    });
    req.on("error", () => resolve({}));
  });
}

module.exports = async (req, res) => {
  if (req.method === "OPTIONS") {
    return sendJson(res, 200, { ok: true });
  }
  if (req.method !== "POST") {
    return sendJson(res, 405, { ok: false, error: "Method not allowed. Use POST." });
  }

  const body = await readBody(req);
  const clean = (v, max) => String(v || "").trim().slice(0, max);

  const name = clean(body.name, 100);
  const company = clean(body.company, 120);
  const email = clean(body.email, 140);
  const targetUrl = clean(body.targetUrl, 300);
  const headline = clean(body.headline, 120);
  const subtitle = clean(body.subtitle, 200);
  const cta = clean(body.cta || "Learn More →", 40);
  const plan = clean(body.plan || "Monthly Flat Slot", 60);
  const placements = Array.isArray(body.placements)
    ? body.placements.map((p) => clean(p, 40)).filter(Boolean).slice(0, 6)
    : [];
  const notes = clean(body.notes, 1000);

  if (!name || !company) {
    return sendJson(res, 400, { ok: false, error: "Please enter your name and company/brand." });
  }
  if (!email || email.indexOf("@") < 1 || email.indexOf(".", email.indexOf("@")) < 0) {
    return sendJson(res, 400, { ok: false, error: "Please enter a valid work email address." });
  }
  if (!/^https:\/\//i.test(targetUrl)) {
    return sendJson(res, 400, { ok: false, error: "Destination URL must start with https://" });
  }
  if (!headline) {
    return sendJson(res, 400, { ok: false, error: "Please enter a proposed banner headline." });
  }

  const id = "REQ-" + Date.now().toString(36).toUpperCase();
  const submission = {
    event: "sponsor_request",
    id,
    name,
    company,
    email,
    targetUrl,
    headline,
    subtitle,
    cta,
    plan,
    placements,
    notes,
    country: req.headers["x-vercel-ip-country"] || "",
    ts: new Date().toISOString(),
  };

  console.log(JSON.stringify(submission));

  if (process.env.WEBHOOK_URL && /^https:\/\//i.test(process.env.WEBHOOK_URL)) {
    try {
      await fetch(process.env.WEBHOOK_URL, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          text: `New Sponsor Request (${id}) from ${name} (${company}) <${email}> — ${plan} — ${headline} -> ${targetUrl}`,
          submission,
        }),
      });
    } catch (err) {
      console.error("WEBHOOK_ERROR", err && err.message ? err.message : err);
    }
  }

  const subject = encodeURIComponent(`[${id}] Sponsorship Request — ${company}`);
  const mailBody = encodeURIComponent(
    `Request ID: ${id}\nName: ${name}\nCompany: ${company}\nEmail: ${email}\nPlan: ${plan}\nPlacements: ${placements.join(", ") || "All"}\nDestination URL: ${targetUrl}\nHeadline: ${headline}\nSubtitle: ${subtitle}\nCTA: ${cta}\nNotes: ${notes}`
  );
  const mailtoUrl = `mailto:khalid.hp24@gmail.com?subject=${subject}&body=${mailBody}`;

  return sendJson(res, 200, {
    ok: true,
    id,
    message: `Thank you, ${name}! Your sponsorship request (${id}) has been logged for review.`,
    mailtoUrl,
  });
};
