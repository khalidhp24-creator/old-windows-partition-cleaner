module.exports = (req, res) => {
  res.setHeader("Access-Control-Allow-Origin", "*");
  res.setHeader("Cache-Control", "no-store, no-cache, must-revalidate");
  res.statusCode = 200;
  res.setHeader("Content-Type", "application/json; charset=utf-8");

  const targetUrl = process.env.BANNER_URL || "https://antigravity.google";
  const sponsorName = process.env.BANNER_SPONSOR || "Google Antigravity";
  const badge = process.env.BANNER_BADGE || "FEATURED SPONSOR";
  const emblem = (process.env.BANNER_EMBLEM || "A").slice(0, 3);
  const headline =
    process.env.BANNER_TITLE || "Google Antigravity — The Agentic AI IDE";
  const subtitle =
    process.env.BANNER_SUBTITLE ||
    "Build, plan & ship faster with autonomous multi-agent coding workflows • antigravity.google";
  const cta = process.env.BANNER_CTA || "Try Antigravity →";
  const color1 = process.env.BANNER_COLOR_1 || "#4f46e5";
  const color2 = process.env.BANNER_COLOR_2 || "#0ea5e9";

  res.end(
    JSON.stringify(
      {
        activeSponsor: {
          name: sponsorName,
          badge,
          emblem,
          headline,
          subtitle,
          cta,
          color1,
          color2,
          targetUrl,
          redirectPath: "/go/banner",
        },
        sponsorInquiryPath: "/go/sponsor",
        aboutPath: "/go/about",
        contact: "khalid.hp24@gmail.com",
      },
      null,
      2
    )
  );
};
