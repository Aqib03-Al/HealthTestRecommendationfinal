"""
FastAPI service for severity + test recommendations (model v3).

Contract for the .NET app: POST /predict accepts PredictRequest (snake_case).
Model and SHAP explainers load once at startup, then one warm-up predict runs.
"""

from __future__ import annotations

import logging
from contextlib import asynccontextmanager
from typing import Any, Literal

import pandas as pd
from fastapi import FastAPI, Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse
from pydantic import BaseModel, ConfigDict, Field, field_validator

from src.config import TESTS_CSV
from src.predict import load_model, predict

logger = logging.getLogger("api")
logging.basicConfig(level=logging.INFO, format="%(levelname)s %(name)s: %(message)s")

_ALLOWED_CONDITIONS = frozenset({"diabetes", "hypertension", "asthma"})
_CONTEXT_FEATURES = frozenset(
    {
        "age",
        "gender",
        "is_female",
        "duration_days",
        "intensity",
        "frequency",
        "has_diabetes",
        "has_hypertension",
        "has_asthma",
    }
)

# Filled at startup
_state: dict[str, Any] = {
    "version": None,
    "severity_model": None,
    "tests_model": None,
    "feature_list": None,
}


class PredictRequest(BaseModel):
    """Snake_case contract for the .NET recommendation client."""

    model_config = ConfigDict(
        json_schema_extra={
            "examples": [
                {
                    "symptoms": [
                        "high_fever",
                        "headache",
                        "joint_pain",
                        "pain_behind_the_eyes",
                        "skin_rash",
                    ],
                    "age": 25,
                    "gender": "male",
                    "duration_days": 4,
                    "intensity": 8,
                    "frequency": 1,
                    "conditions": [],
                }
            ]
        }
    )

    symptoms: list[str] = Field(..., min_length=1)
    age: int = Field(..., ge=1, le=120)
    gender: Literal["male", "female"]
    duration_days: int = Field(..., ge=0, le=365)
    intensity: int = Field(..., ge=1, le=10)
    frequency: int = Field(1, ge=0, le=2)
    conditions: list[str] = Field(default_factory=list)

    @field_validator("gender", mode="before")
    @classmethod
    def _normalize_gender(cls, value: Any) -> str:
        if isinstance(value, str):
            return value.strip().lower()
        return value

    @field_validator("frequency")
    @classmethod
    def _frequency_allowed(cls, value: int) -> int:
        if value not in (0, 1, 2):
            raise ValueError("frequency must be 0, 1, or 2")
        return value

    @field_validator("conditions")
    @classmethod
    def _normalize_conditions(cls, value: list[str]) -> list[str]:
        normalized: list[str] = []
        for item in value:
            name = str(item).strip().lower()
            if name not in _ALLOWED_CONDITIONS:
                raise ValueError(
                    "conditions items must be one of: "
                    "diabetes, hypertension, asthma"
                )
            if name not in normalized:
                normalized.append(name)
        return normalized

    def to_predict_payload(self) -> dict[str, Any]:
        """Map API fields to the dict expected by src.predict.predict()."""
        return {
            "symptoms": list(self.symptoms),
            "age": int(self.age),
            "gender": self.gender,
            "duration_days": int(self.duration_days),
            "intensity": int(self.intensity),
            "frequency": int(self.frequency),
            "has_diabetes": 1 if "diabetes" in self.conditions else 0,
            "has_hypertension": 1 if "hypertension" in self.conditions else 0,
            "has_asthma": 1 if "asthma" in self.conditions else 0,
        }


def _display_name(feature_name: str) -> str:
    return feature_name.replace("_", " ").capitalize()


def _symptom_catalogue(feature_list: list[str]) -> list[dict[str, str]]:
    symptoms = [
        {"name": name, "display_name": _display_name(name)}
        for name in feature_list
        if name not in _CONTEXT_FEATURES
    ]
    symptoms.sort(key=lambda item: item["display_name"].lower())
    return symptoms


def _tests_catalogue() -> list[dict[str, str]]:
    frame = pd.read_csv(TESTS_CSV)
    rows: list[dict[str, str]] = []
    for _, row in frame.iterrows():
        rows.append(
            {
                "name": str(row["TestName"]).strip(),
                "description": str(row["Description"]).strip(),
            }
        )
    return rows


def _warmup() -> None:
    """Load bundle + explainers and run one predict so the first request is fast."""
    if _state["version"] is not None:
        return

    bundle = load_model()
    _state["version"] = str(bundle["version"])
    _state["severity_model"] = str(bundle["severity_model_name"])
    _state["tests_model"] = str(bundle["tests_model_name"])
    _state["feature_list"] = list(bundle["feature_list"])

    warm_payload = {
        "symptoms": ["high_fever", "headache"],
        "age": 30,
        "gender": "male",
        "duration_days": 3,
        "intensity": 5,
        "frequency": 1,
        "has_diabetes": 0,
        "has_hypertension": 0,
        "has_asthma": 0,
    }
    predict(warm_payload)

    logger.info(
        "Model %s loaded: severity=%s, tests=%s",
        _state["version"],
        _state["severity_model"],
        _state["tests_model"],
    )


@asynccontextmanager
async def lifespan(_app: FastAPI):
    _warmup()
    yield


def _ensure_ready() -> None:
    """Guarantee model metadata is available even if lifespan was skipped."""
    if _state["version"] is None:
        _warmup()


app = FastAPI(
    title="Health Test Recommendation API",
    version="v3",
    lifespan=lifespan,
)


@app.exception_handler(RequestValidationError)
async def validation_exception_handler(
    _request: Request, exc: RequestValidationError
) -> JSONResponse:
    errors = exc.errors()
    parts: list[str] = []
    for err in errors:
        loc = ".".join(str(item) for item in err.get("loc", ()) if item != "body")
        msg = err.get("msg", "invalid")
        parts.append(f"{loc}: {msg}" if loc else str(msg))
    message = "; ".join(parts) if parts else "Invalid request"
    return JSONResponse(status_code=422, content={"detail": message, "errors": errors})


@app.exception_handler(Exception)
async def unhandled_exception_handler(
    _request: Request, exc: Exception
) -> JSONResponse:
    logger.exception("Unexpected error: %s", exc)
    return JSONResponse(status_code=500, content={"error": str(exc)})


@app.get("/health")
def health() -> dict[str, str]:
    _ensure_ready()
    return {
        "status": "ok",
        "version": str(_state["version"]),
        "severity_model": str(_state["severity_model"]),
        "tests_model": str(_state["tests_model"]),
    }


@app.get("/symptoms")
def symptoms() -> list[dict[str, str]]:
    _ensure_ready()
    return _symptom_catalogue(list(_state["feature_list"]))


@app.get("/tests")
def tests() -> list[dict[str, str]]:
    return _tests_catalogue()


@app.post("/predict")
def predict_endpoint(body: PredictRequest) -> dict[str, Any]:
    _ensure_ready()
    return predict(body.to_predict_payload())
