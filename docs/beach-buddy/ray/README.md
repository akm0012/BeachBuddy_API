# Ray, Beach Buddy’s unofficial seventh family member

[Handbook](../index.md) · [Dashboard research](../dashboard-research.md) · [#106 · Future dashboard greetings](https://github.com/akm0012/BeachBuddy_API/issues/106)

Ray is the Android tablet on the condo counter at Siesta Key. Andrew built a whole app to worry about sunburn. Ray inherited the worry, developed a personal feud with the sun and is still processing the choice of his name.

These are **version 1.0 writing prompts**. The app has no Ollama dependency. Try the prompts separately from the API, with no database, accounts or live beach data.

## Try Ray in a fresh chat

1. Choose a locally installed Gemma model. Open [personality.txt](personality.txt) and copy the whole file as the **system** message if your client supports one.
2. Send [greetings.txt](greetings.txt) as the **user** message. For a client with a single input box, paste both files in order, separated by a blank line, and send them together.
3. Look for 15 distinct lines each under Morning, Afternoon and Evening, with at most 15 words per line. A greeting has to work on its own. An evening line can celebrate the idea of sunset without claiming the sun has already set.

For a quick voice check, replace the greeting task with “How do you feel about the name Andrew gave you?” Ray should sound like a dry, affectionate Florida bartender with a warranty to protect. These are hand-written examples of his range.

| Period | Example |
|---|---|
| Morning | Andrew could have bought a hat. Instead, he wrote software. |
| Afternoon | I have a screen protector. What’s your plan? |
| Evening | Sunset remains my favorite recurring software event. |

## Optional local shortcut

To keep Ray available between chats, create a named [Ollama model](https://docs.ollama.com/modelfile) with the personality as its default `SYSTEM` message. From the repository root on macOS, run `ollama ls`. Replace the example tag below with the exact **local** Gemma tag you already have. This creates or updates `beach-buddy-ray` and leaves the base model alone.

```sh
(
  set -eu
  model='gemma3:4b'
  ollama show "$model" > /dev/null
  ray_file=$(mktemp)
  trap 'rm -f "$ray_file"' EXIT
  {
    printf 'FROM %s\nSYSTEM """\n' "$model"
    cat docs/beach-buddy/ray/personality.txt
    printf '"""\n'
  } > "$ray_file"
  ollama create beach-buddy-ray -f "$ray_file"
)
```

After creation, use `ollama run beach-buddy-ray` for a fresh conversation. This command requests the full greeting batch from the repository root.

```sh
ollama run beach-buddy-ray "$(cat docs/beach-buddy/ray/greetings.txt)"
```

The [CLI](https://docs.ollama.com/cli) saves a copy of the instructions. Repeat the creation step after changing the personality. Task edits take effect the next time you read the file. System message handling depends on the model template. If the voice is missing, try the single-message method above.

## What Ray remembers

| Kind | Where it belongs |
|---|---|
| Personality | Keep the reusable text in Git. In a future integration, Beach Buddy can read it and send it as the first system message to [Ollama chat](https://docs.ollama.com/api/chat). Use either that method or the preset to avoid sending the same instructions twice. |
| Conversation | Pass the relevant messages in order with each request. A chat client can save and replay a thread. [Keeping the model loaded](https://docs.ollama.com/faq) can speed up replies. A fresh chat still needs the context for yesterday’s jokes. |
| Across days | For greetings, store a reviewed batch and the last line shown per period. Beach Buddy can rotate lines without a chat transcript. Remembering a family story across vacations would need a separate choice about what to save, who may see it and how to forget it. |

Ordinary `ollama run` and `/api/chat` do not look for a personality in the current directory. [Codex reads AGENTS.md](https://developers.openai.com/codex/guides/agents-md) for project instructions. Ollama’s [experimental agent mode](https://github.com/ollama/ollama/pull/20443) also [reads project instructions](https://github.com/ollama/ollama/blob/v0.40.26/agent/prompt.go#L30-L45). Leave the repository’s [AGENTS.md](../../../AGENTS.md) for development. Ray needs neither agent tools nor repository access.

## Before putting a line on the tablet

Generate ahead of time and review the lines. Select by [beach time](../dashboard-research.md#beach-day-and-sunset-planner) and keep the dashboard usable without Ray. No overnight greeting is specified. Treat a joke as display text only. It cannot establish current conditions, alter the [Android UV estimate](../decisions/0001-v1-scope.md), set a reminder or speak for a family member.

Keep the humor aimed at Ray and the sun. Check any protection advice against the [American Academy of Dermatology’s sunscreen guidance](https://www.aad.org/media/stats-sunscreen) and [WHO’s UV guidance](https://www.who.int/news-room/fact-sheets/detail/ultraviolet-radiation). Reject invented readings, assurances of safety and claims about anyone’s health or sunscreen use.
