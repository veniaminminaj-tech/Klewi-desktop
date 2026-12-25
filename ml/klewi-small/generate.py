import argparse
import json
from pathlib import Path

import torch
from safetensors.torch import load_file
from model import KlewiSmall


def clip_utf8(text, limit):
    raw = text.encode("utf-8")[-limit:]
    return raw.decode("utf-8", errors="ignore")


def sample_next(logits, temperature, top_k, greedy):
    if greedy:
        return torch.argmax(logits, dim=-1, keepdim=True)
    logits = logits / max(temperature, 1e-5)
    if top_k > 0:
        values, _ = torch.topk(logits, min(top_k, logits.shape[-1]))
        logits = logits.masked_fill(logits < values[:, -1, None], float("-inf"))
    return torch.multinomial(torch.softmax(logits, dim=-1), 1)


def main():
    parser = argparse.ArgumentParser(description="Run a trained Klewi byte-level model.")
    parser.add_argument("--prompt", default="Привіт! Чим ти можеш допомогти?")
    parser.add_argument("--model-dir", default="output")
    parser.add_argument("--new-bytes", type=int, default=128)
    parser.add_argument("--temperature", type=float, default=0.75)
    parser.add_argument("--top-k", type=int, default=32)
    parser.add_argument("--greedy", action="store_true", help="Always choose the most likely next byte")
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--web", action="store_true", help="Search the web and add a short result to the prompt")
    args = parser.parse_args()

    if args.new_bytes < 1 or args.top_k < 0 or args.temperature <= 0:
        parser.error("--new-bytes and --temperature must be positive; --top-k cannot be negative")

    torch.manual_seed(args.seed)
    prompt = args.prompt
    if args.web:
        from internet import search_web
        results = search_web(args.prompt, limit=3)
        if results:
            print("Web sources:")
            for result in results:
                print(f"- {result['title']}: {result['url']}")
            context = results[0]["snippet"]
            prompt = "User: " + clip_utf8(args.prompt, 48) + "\\nContext: " + clip_utf8(context, 52)
        else:
            print("No usable public web results found; generating without web context.")

    if not prompt.startswith("User:"):
        prompt = "User: " + prompt
    if "\\nKlewi:" not in prompt:
        prompt += "\\nKlewi:"

    model_dir = Path(args.model_dir)
    cfg = json.loads((model_dir / "config.json").read_text(encoding="utf-8"))
    model = KlewiSmall(
        vocab_size=cfg["vocab_size"], width=cfg["width"], layers=cfg["layers"],
        heads=cfg["heads"], max_seq=cfg["max_seq"]
    )
    model_file = cfg.get("model_file", "klewi-small.safetensors")
    model.load_state_dict(load_file(str(model_dir / model_file)))
    model.eval()

    ids = torch.tensor([list(prompt.encode("utf-8"))], dtype=torch.long)
    generated = []
    with torch.inference_mode():
        for _ in range(args.new_bytes):
            context = ids[:, -cfg["max_seq"]:]
            logits = model(context)[:, -1, :]
            next_id = sample_next(logits, args.temperature, args.top_k, args.greedy)
            token = int(next_id.item())
            generated.append(token)
            ids = torch.cat([ids, next_id], dim=1)
            if token == 10 and len(generated) >= 8:
                break

    print(bytes(ids[0].tolist()).decode("utf-8", errors="replace"))


if __name__ == "__main__":
    main()
