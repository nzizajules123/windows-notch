# The website mascot's AI (Cloudflare Worker)

The mascot on the website answers from built-in knowledge on its own. To let it answer **any** question with Gemini,
deploy this small Worker once. Your Gemini key stays secret inside Cloudflare: visitors never see it.

It's free (Cloudflare's free plan allows 100,000 requests a day) and takes about 5 minutes.

## Steps

1. **Make a new Gemini key just for the website** at <https://aistudio.google.com> → *Get API key* → *Create API key*.
   Use a separate key from the one in your notch, so the website can never use up your own quota.
2. **Create a Cloudflare account** at <https://dash.cloudflare.com/sign-up> (free).
3. In the dashboard: **Workers & Pages → Create → Create Worker**. Name it `notch-ai`, click **Deploy**.
4. Click **Edit code**, delete everything, paste the whole of [`notch-ai.js`](notch-ai.js), and click **Deploy**.
5. Go to the Worker's **Settings → Variables and Secrets → Add**:
   - Type **Secret**, name `GEMINI_KEY`, value: the key from step 1. Save.
   - (optional) Type **Text**, name `DAILY_LIMIT`, value e.g. `500` — the most questions the whole site answers a day.
6. Copy the Worker's address, e.g. `https://notch-ai.your-name.workers.dev`.
7. In this repo, open [`docs/site/config.js`](../docs/site/config.js) and set:
   ```js
   export const AI_URL = "https://notch-ai.your-name.workers.dev/ask";
   ```
   Commit and push. The website updates in a minute or two, and the mascot now answers with Gemini.

(Or tell Claude the Worker address and it will do step 7 for you.)

## What protects your key and quota

- The key is a Cloudflare **secret**: it never appears in the website or in this repo.
- Only the website (`nzizajules123.github.io`) may call the Worker.
- Each visitor gets 20 questions an hour; the whole site gets `DAILY_LIMIT` a day (500 by default).
- Questions are cut to 500 characters and answers to a few sentences, and the mascot only talks about Notch.
- For a hard cap you can also set a quota for the key in Google Cloud (*APIs & Services → Generative Language API →
  Quotas*).
