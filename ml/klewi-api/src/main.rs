use anyhow::{bail, Context, Result};
use axum::{
    extract::State,
    http::{HeaderMap, StatusCode},
    routing::{get, post},
    Json, Router,
};
use candle_core::{safetensors, D, Device, Tensor};
use candle_nn::{Activation, LayerNorm, Module};
use serde::{Deserialize, Serialize};
use std::{
    collections::HashMap,
    env,
    fs,
    path::Path,
    sync::Arc,
};

#[derive(Debug, Deserialize)]
struct ModelConfig {
    vocab_size: usize,
    width: usize,
    layers: usize,
    heads: usize,
    max_seq: usize,
    #[serde(default)]
    model_file: String,
}

#[derive(Clone)]
struct Block {
    qkv_w: Tensor,
    qkv_b: Tensor,
    attn_w: Tensor,
    attn_b: Tensor,
    ff1_w: Tensor,
    ff1_b: Tensor,
    ff2_w: Tensor,
    ff2_b: Tensor,
    norm1: LayerNorm,
    norm2: LayerNorm,
}

struct KlewiModel {
    token_w: Tensor,
    position_w: Tensor,
    blocks: Vec<Block>,
    norm: LayerNorm,
    width: usize,
    heads: usize,
    max_seq: usize,
    device: Device,
}

impl KlewiModel {
    fn tensor(weights: &HashMap<String, Tensor>, name: &str) -> Result<Tensor> {
        weights
            .get(name)
            .cloned()
            .with_context(|| format!("checkpoint is missing tensor: {name}"))
    }

    fn layer_norm(weights: &HashMap<String, Tensor>, prefix: &str) -> Result<LayerNorm> {
        let weight = Self::tensor(weights, &format!("{prefix}.weight"))?;
        let bias = Self::tensor(weights, &format!("{prefix}.bias"))?;
        Ok(LayerNorm::new(weight, bias, 1e-5))
    }

    fn load(model_path: &Path, config_path: &Path) -> Result<Self> {
        let config: ModelConfig = serde_json::from_slice(
            &fs::read(config_path).with_context(|| format!("reading {}", config_path.display()))?
        ).context("parsing model config")?;

        if config.vocab_size != 256 {
            bail!("expected byte vocabulary 256, got {}", config.vocab_size);
        }
        if config.width == 0 || config.heads == 0 || config.width % config.heads != 0 {
            bail!("invalid model width/heads in config");
        }
        if config.layers == 0 || config.max_seq < 2 {
            bail!("invalid model layers/context length in config");
        }

        let device = Device::Cpu;
        let weights = safetensors::load(model_path, &device)
            .with_context(|| format!("loading {}", model_path.display()))?;

        let token_w = Self::tensor(&weights, "token.weight")?;
        let position_w = Self::tensor(&weights, "position.weight")?;
        let mut blocks = Vec::with_capacity(config.layers);

        for i in 0..config.layers {
            let root = format!("blocks.layers.{i}");
            let attn = format!("{root}.self_attn");
            blocks.push(Block {
                qkv_w: Self::tensor(&weights, &format!("{attn}.in_proj_weight"))?,
                qkv_b: Self::tensor(&weights, &format!("{attn}.in_proj_bias"))?,
                attn_w: Self::tensor(&weights, &format!("{attn}.out_proj.weight"))?,
                attn_b: Self::tensor(&weights, &format!("{attn}.out_proj.bias"))?,
                ff1_w: Self::tensor(&weights, &format!("{root}.linear1.weight"))?,
                ff1_b: Self::tensor(&weights, &format!("{root}.linear1.bias"))?,
                ff2_w: Self::tensor(&weights, &format!("{root}.linear2.weight"))?,
                ff2_b: Self::tensor(&weights, &format!("{root}.linear2.bias"))?,
                norm1: Self::layer_norm(&weights, &format!("{root}.norm1"))?,
                norm2: Self::layer_norm(&weights, &format!("{root}.norm2"))?,
            });
        }

        let norm = Self::layer_norm(&weights, "norm")?;

        if token_w.dims() != [config.vocab_size, config.width] {
            bail!("token embedding shape does not match config: {:?}", token_w.dims());
        }
        if position_w.dims() != [config.max_seq, config.width] {
            bail!("position embedding shape does not match config: {:?}", position_w.dims());
        }

        Ok(Self {
            token_w,
            position_w,
            blocks,
            norm,
            width: config.width,
            heads: config.heads,
            max_seq: config.max_seq,
            device,
        })
    }

    fn linear(x: &Tensor, weight: &Tensor, bias: &Tensor) -> Result<Tensor> {
        x.matmul(&weight.transpose(0, 1)?)?.broadcast_add(bias)
    }

    fn forward_last_logits(&self, ids: &[u32]) -> Result<Vec<f32>> {
        let seq = ids.len();
        if seq == 0 || seq > self.max_seq {
            bail!("input sequence length is outside the model context");
        }

        let indexes = Tensor::from_vec(ids.to_vec(), (seq,), &self.device)?;
        let token = self.token_w.index_select(&indexes, 0)?
            .reshape((1, seq, self.width))?
            .affine((self.width as f64).sqrt(), 0.0)?;
        let position = self.position_w.narrow(0, 0, seq)?.unsqueeze(0)?;
        let mut x = (&token + &position)?;

        let head_dim = self.width / self.heads;
        let mut mask = vec![0f32; seq * seq];
        for row in 0..seq {
            for col in (row + 1)..seq {
                mask[row * seq + col] = -1.0e9;
            }
        }
        let mask = Tensor::from_vec(mask, (1, 1, seq, seq), &self.device)?;

        for block in &self.blocks {
            let residual = x.clone();
            let h = block.norm1.forward(&x)?;
            let qkv = Self::linear(&h, &block.qkv_w, &block.qkv_b)?
                .reshape((1, seq, 3, self.heads, head_dim))?
                .permute((2, 0, 3, 1, 4))?;
            let q = qkv.get(0)?;
            let k = qkv.get(1)?;
            let v = qkv.get(2)?;

            let scores = q.matmul(&k.transpose(2, 3)?)?
                .affine(1.0 / (head_dim as f64).sqrt(), 0.0)?
                .broadcast_add(&mask)?;
            let probabilities = candle_nn::ops::softmax(&scores, D::Minus1)?;
            let attended = probabilities.matmul(&v)?
                .transpose(1, 2)?
                .contiguous()?
                .reshape((1, seq, self.width))?;
            let attended = Self::linear(&attended, &block.attn_w, &block.attn_b)?;
            x = (&residual + &attended)?;

            let residual = x.clone();
            let h = block.norm2.forward(&x)?;
            let ff = Self::linear(&h, &block.ff1_w, &block.ff1_b)?;
            let ff = Activation::Gelu.forward(&ff)?;
            let ff = Self::linear(&ff, &block.ff2_w, &block.ff2_b)?;
            x = (&residual + &ff)?;
        }

        let x = self.norm.forward(&x)?;
        let logits = x.matmul(&self.token_w.transpose(0, 1)?)?
            .narrow(1, seq - 1, 1)?
            .reshape((256,))?;
        Ok(logits.to_vec1::<f32>()?)
    }

    fn generate(&self, prompt: &str, max_new_tokens: usize) -> Result<String> {
        let mut ids: Vec<u32> = prompt.as_bytes().iter().map(|b| *b as u32).collect();
        if ids.is_empty() {
            ids.push(b' ' as u32);
        }
        if ids.len() > self.max_seq {
            ids.drain(..ids.len() - self.max_seq);
        }

        let mut generated = Vec::with_capacity(max_new_tokens);
        for _ in 0..max_new_tokens {
            let logits = self.forward_last_logits(&ids)?;
            let next = logits
                .iter()
                .enumerate()
                .max_by(|a, b| a.1.total_cmp(b.1))
                .map(|(index, _)| index as u32)
                .context("model returned no logits")?;
            ids.push(next);
            generated.push(next as u8);
            if ids.len() > self.max_seq {
                ids.remove(0);
            }
        }
        Ok(String::from_utf8_lossy(&generated).trim().to_string())
    }
}

#[derive(Clone)]
struct AppState {
    model: Arc<KlewiModel>,
    api_key: Arc<String>,
}

#[derive(Debug, Deserialize)]
struct ChatRequest {
    message: String,
    #[serde(default)]
    history: Vec<HistoryMessage>,
}

#[derive(Debug, Deserialize)]
struct HistoryMessage {
    role: String,
    content: String,
}

#[derive(Debug, Serialize)]
struct ChatResponse {
    reply: String,
}

async fn health() -> Json<serde_json::Value> {
    Json(serde_json::json!({"ok": true, "service": "klewi-api"}))
}

async fn chat(
    State(state): State<AppState>,
    headers: HeaderMap,
    Json(body): Json<ChatRequest>,
) -> Result<Json<ChatResponse>, (StatusCode, String)> {
    let supplied = headers.get("x-api-key").and_then(|v| v.to_str().ok()).unwrap_or("");
    if supplied != state.api_key.as_str() {
        return Err((StatusCode::UNAUTHORIZED, "invalid API key".into()));
    }
    if body.message.trim().is_empty() {
        return Err((StatusCode::BAD_REQUEST, "message cannot be empty".into()));
    }
    if body.message.len() > 4000 {
        return Err((StatusCode::PAYLOAD_TOO_LARGE, "message is too long".into()));
    }

    let mut prompt = String::new();
    for item in body.history.iter().rev().take(8).rev() {
        let role = if item.role == "assistant" { "Assistant" } else { "User" };
        prompt.push_str(role);
        prompt.push_str(": ");
        prompt.push_str(&item.content);
        prompt.push('\n');
    }
    prompt.push_str("User: ");
    prompt.push_str(&body.message);
    prompt.push_str("\nAssistant:");

    // Keep a small byte-level context for the small model and free-tier RAM.
    if prompt.len() > 240 {
        let start = prompt.len() - 240;
        let start = prompt.char_indices().map(|(i, _)| i).find(|i| *i >= start).unwrap_or(0);
        prompt = prompt[start..].to_string();
    }

    let model = state.model.clone();
    let reply = tokio::task::spawn_blocking(move || model.generate(&prompt, 80))
        .await
        .map_err(|e| (StatusCode::INTERNAL_SERVER_ERROR, e.to_string()))?
        .map_err(|e| (StatusCode::INTERNAL_SERVER_ERROR, e.to_string()))?;

    Ok(Json(ChatResponse { reply }))
}

#[tokio::main]
async fn main() -> Result<()> {
    tracing_subscriber::fmt()
        .with_env_filter(env::var("RUST_LOG").unwrap_or_else(|_| "info".into()))
        .init();

    let model_path = env::var("KLEWI_MODEL_PATH")
        .unwrap_or_else(|_| "models/klewi-medium.safetensors".into());
    let config_path = env::var("KLEWI_CONFIG_PATH")
        .unwrap_or_else(|_| "models/config.json".into());
    let api_key = env::var("KLEWI_API_KEY")
        .context("KLEWI_API_KEY must be set in the Render environment")?;
    if api_key.len() < 24 {
        bail!("KLEWI_API_KEY must be at least 24 characters");
    }

    tracing::info!("Loading model weights from {model_path}");
    let model = KlewiModel::load(Path::new(&model_path), Path::new(&config_path))?;
    tracing::info!(
        "Klewi model loaded: width={}, layers={}, heads={}, context={}",
        model.width, model.blocks.len(), model.heads, model.max_seq
    );

    let state = AppState {
        model: Arc::new(model),
        api_key: Arc::new(api_key),
    };
    let app = Router::new()
        .route("/health", get(health))
        .route("/chat", post(chat))
        .with_state(state);

    let port: u16 = env::var("PORT").unwrap_or_else(|_| "10000".into()).parse()?;
    let listener = tokio::net::TcpListener::bind(("0.0.0.0", port)).await?;
    tracing::info!("Klewi API listening on 0.0.0.0:{port}");
    axum::serve(listener, app).await?;
    Ok(())
}
