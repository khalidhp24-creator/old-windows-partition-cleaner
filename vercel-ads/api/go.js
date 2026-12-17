const ROUTES = {
  banner: process.env.BANNER_URL || "https://antigravity.google",
  antigravity: process.env.ANTIGRAVITY_URL || "https://antigravity.google",
  sponsor:
    process.env.SPONSOR_URL ||
    "https://oldwincleaner-ads.vercel.app/sponsor",
  about:
    process.env.ABOUT_URL ||
    "https://oldwincleaner-ads.vercel.app/about",
  hub: "https://oldwincleaner-ads.vercel.app/hub",
  download:
    "https://github.com/khalidhp24-creator/old-windows-partition-cleaner/releases/latest",
  github:
    "https://github.com/khalidhp24-creator/old-windows-partition-cleaner",
};

const FALLBACK = "https://oldwincleaner-ads.vercel.app/";

module.exports = (req, res) => {
  const url = new URL(req.url, `https://${req.headers.host || "localhost"}`);
  const slot = (url.searchParams.get("slot") || "banner").toLowerCase().trim();
  const src = (url.searchParams.get("src") || "direct").slice(0, 32);
  const v = (url.searchParams.get("v") || "").slice(0, 24);

  let target = ROUTES[slot] || FALLBACK;
  if (!/^https:\/\//i.test(target) && !/^mailto:/i.test(target)) {
    target = FALLBACK;
  }

  console.log(
    JSON.stringify({
      event: "ad_click",
      slot,
      src,
      v,
      target,
      country: req.headers["x-vercel-ip-country"] || "",
      ts: new Date().toISOString(),
    })
  );

  res.statusCode = 302;
  res.setHeader("Location", target);
  res.setHeader("Cache-Control", "no-store, no-cache, must-revalidate");
  res.end();
};
