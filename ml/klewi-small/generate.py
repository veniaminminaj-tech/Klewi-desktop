import argparse
import json
from pathlib import Path

import torch
from safetensors.torch import load_file
from model import KlewiSmall


def clip_utf8(text, limit):
    raw = text.encode("utf-8")[-limit:]
    return raw.decode("utf-8", errors="ignore")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--prompt", default="Привіт, я Klewi.")
    parser.add_argument("--model-dir", default="output")
    parser.add_argument("--new-bytes", type=int, default=160)
    parser.add_argument("--web", action="store_true", help="Search the web and add a short result to the prompt")
    args = parser.parse_args()

    prompt = args.prompt
    if args.web:
        from internet import search_web
        results = search_web(args.prompt, limit=3)
        if results:
            print("Web sources:")
            for result in results:
                print(f"- {result['title']}: {result['url']}")
            # The model has a 128-byte context window, so only a tiny extract fits.
            context = results[0]["snippet"]
            prompt = "Q: " + clip_utf8(args.prompt, 48) + " Context: " + clip_utf8(context, 52) + " A:"
        else:
            print("No usable public web results found; generating without web context.")

    cfg = json.loads((Path(args.model_dir) / "config.json").read_text(encoding="utf-8"))
    model = KlewiSmall(
        vocab_size=cfg["vocab_size"], width=cfg["width"], layers=cfg["layers"],
        heads=cfg["heads"], max_seq=cfg["max_seq"]
    )
    model.load_state_dict(load_file(str(Path(args.model_dir) / "klewi-small.safetensors")))
    model.eval()
    ids = torch.tensor([list(prompt.encode("utf-8"))], dtype=torch.long)
    with torch.no_grad():
        for _ in range(args.new_bytes):
            context = ids[:, -cfg["max_seq"]:]
            logits = model(context)[:, -1, :]
            next_id = torch.multinomial(torch.softmax(logits / 0.9, dim=-1), 1)
            ids = torch.cat([ids, next_id], dim=1)
    print(bytes(ids[0].tolist()).decode("utf-8", errors="replace"))


if __name__ == "__main__":
    main()
