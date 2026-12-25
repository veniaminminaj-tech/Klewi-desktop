# Klewi Small

A tiny byte-level Transformer language-model experiment trained from scratch on CPU.

## What this is

- Small causal Transformer (about 1M parameters, not a Gemma replacement).
- UTF-8 byte tokenizer (256 token IDs; no tokenizer training step).
- PyTorch CPU training.
- Weights saved as `.safetensors`.
- GitHub Actions workflow uploads trained weights as a build artifact.

The starter data is a pipeline smoke test, not enough to produce a capable chatbot. Add a large, licensed, high-quality corpus before expecting useful language generation. Do not add private conversations or personal data without permission.

## Anti-Slop training data

`data/anti_slop.md` contains the user's Imscrazydew Anti-Slop skill, copied from [the original repository](https://github.com/veniaminminaj-tech/Imacrazydews-antiaislop-min-tokens) under its MIT license. It is included in the default training dataset.

The skill's principles cover correctness, minimal complete changes, inspecting existing code, planning non-trivial work, risk assessment, security, exact steps, concise communication, and honest testing reports. This is training text, not a runtime system prompt. The tiny byte-level model may not reliably learn or follow these principles; meaningful instruction following requires a larger model, more examples, and evaluation.

## Run locally on Windows

```powershell
py -m venv .venv
.venv\\Scripts\\Activate.ps1
py -m pip install -r ml/klewi-small/requirements.txt
py ml/klewi-small/internet.py search "Rust ownership"
py ml/klewi-small/internet.py collect "Rust programming basics" --max-pages 3
py ml/klewi-small/train.py --steps 500
py ml/klewi-small/generate.py --prompt "Привіт, Klewi:"
py ml/klewi-small/generate.py --prompt "Поясни ownership у Rust" --web
```

By default, training reads both `data/train.jsonl` and `data/anti_slop.md`:

```powershell
py ml/klewi-small/train.py --steps 500
```

You can pass one or more custom datasets. JSONL files must contain a `text` field; other files are read as plain text or Markdown:

```powershell
py ml/klewi-small/train.py --data ml/klewi-small/data/train.jsonl ml/klewi-small/data/anti_slop.md ml/klewi-small/data/web.jsonl --steps 500
```

## Internet access (no API key)

`internet.py` adds two tools:

- `search "your question"` searches the public web using DuckDuckGo and prints page titles, links, and snippets.
- `collect "topic" --max-pages 3` fetches a few public HTTPS pages and appends their text to `ml/klewi-small/data/web.jsonl`.

`generate.py --web` performs a search for the prompt and adds a short extract from the first result to the model's context. This is experimental: the model has only a 128-byte context window and about 1M parameters, so it will not reliably understand sources or produce grounded answers. Always open and verify the displayed source links yourself.

The collector checks public IP addresses, respects each site's `robots.txt`, accepts HTML only, limits page size, and avoids following redirects. Review collected pages and their sources before training. Only collect material you are allowed to use; do not collect private/personal data or copyrighted books/articles wholesale.

Web tools are retrieval utilities, not a magical change to model weights. Training on collected text changes weights only after you run the trainer. More steps do not replace high-quality, diverse data.

## Train on GitHub Actions

Open **Actions → Train Klewi Small (CPU) → Run workflow**. Choose the number of steps. The workflow uses the default datasets, including Anti-Slop, and uploads `klewi-small-model` as an artifact. Download it from the completed workflow run.

GitHub Actions is not a permanent training server. It has runtime and usage limits; artifacts expire according to repository settings. This workflow does not commit model weights into the source repository.

## Dataset format

One JSON object per line:

```json
{"text":"Your licensed training text here."}
```

## Limitations

This is a next-byte prediction prototype, not an instruction-tuned assistant. Its behavior depends heavily on dataset size, quality, model capacity, and evaluation. Training on a policy document alone does not make a small model consistently obey it.
