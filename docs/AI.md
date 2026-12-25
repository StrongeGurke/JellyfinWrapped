# AI

Everything here is optional. Without an AI the review is complete.

## For users

Open your review, click **Make it yours** (the sliders at the top) and choose **AI**.

- **With any AI chat**: click **Copy the text for the AI**, send it to ChatGPT, Claude, Gemini or another assistant, and paste its whole answer. No key is needed.
- **With the AI of this server**, if your administrator connected one: click **Create my version**.
- **With your own API key**: choose the provider, enter the key, load the models and pick one. The key is used for that request only.

Tell it what you want ("like a film noir detective", "as a nature documentary") and in which language. You can turn the result off or remove it at any time.

## For administrators

**Dashboard > Wrapped > AI**:

| Provider | Key | Model |
| --- | --- | --- |
| Claude (Anthropic) | [platform.claude.com](https://platform.claude.com) | `claude-opus-5-6` if left empty |
| OpenAI | [platform.openai.com](https://platform.openai.com) | Choose from the list |
| Gemini (Google) | [aistudio.google.com](https://aistudio.google.com) | Choose from the list |
| OpenRouter | [openrouter.ai](https://openrouter.ai) | Choose from the list |
| Ollama or another compatible server | Usually none | Address such as `http://localhost:11434/v1`, then choose from the list |

A subscription to ChatGPT, Claude or Gemini is usually not an API account. With only a subscription, use copy and paste.

In Docker, `localhost` means the Jellyfin container. Use the address of the machine that runs Ollama.

**Requests per user and day** limits your costs. Failed requests do not count. **House style** is added to every request.

## What is sent

The period, total hours, counts, the top titles with hours or number of plays, genres, decades, favorite hour and weekday, longest streak, names of frequent actors and directors, and the wishes of the user. Not sent: names of users, dates and times of single plays, hidden titles, addresses.

It goes to the provider you chose and is subject to its terms.

## What comes back

The answer is treated as untrusted data: only known fields are read, texts are shortened and shown as text, never as HTML, and colors that cannot be read are corrected.
