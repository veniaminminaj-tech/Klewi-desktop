import math
import torch
from torch import nn

class KlewiSmall(nn.Module):
    """Tiny byte-level causal language model; trained from scratch."""
    def __init__(self, vocab_size=256, width=128, layers=4, heads=4, max_seq=128):
        super().__init__()
        self.max_seq = max_seq
        self.token = nn.Embedding(vocab_size, width)
        self.position = nn.Embedding(max_seq, width)
        layer = nn.TransformerEncoderLayer(
            d_model=width, nhead=heads, dim_feedforward=width * 4,
            dropout=0.1, batch_first=True, norm_first=True, activation="gelu"
        )
        self.blocks = nn.TransformerEncoder(layer, num_layers=layers)
        self.norm = nn.LayerNorm(width)
        self.output = nn.Linear(width, vocab_size, bias=False)
        self.output.weight = self.token.weight

    def forward(self, ids):
        batch, length = ids.shape
        if length > self.max_seq:
            raise ValueError(f"Sequence length {length} exceeds {self.max_seq}")
        pos = torch.arange(length, device=ids.device).unsqueeze(0)
        x = self.token(ids) * math.sqrt(self.token.embedding_dim) + self.position(pos)
        causal_mask = torch.triu(
            torch.ones(length, length, device=ids.device, dtype=torch.bool), diagonal=1
        )
        x = self.blocks(x, mask=causal_mask)
        return self.output(self.norm(x))
