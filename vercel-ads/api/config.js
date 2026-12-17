module.exports = (req, res) => {
  res.setHeader("Access-Control-Allow-Origin", "*");
  res.setHeader("Cache-Control", "no-store");
  res.statusCode = 200;
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.end(
    JSON.stringify(
      {
        activeSponsor: {
          name: "Google Antigravity",
          headline: "Google Antigravity — The Agentic AI IDE",
          subtitle:
            "Build, plan & ship faster with autonomous multi-agent coding workflows",
          targetUrl: process.env.BANNER_URL || "https://antigravity.google",
          redirectPath: "/go/banner",
        },
        sponsorInquiryPath: "/go/sponsor",
        contact: "khalid.hp24@gmail.com",
      },
      null,
      2
    )
  );
};
