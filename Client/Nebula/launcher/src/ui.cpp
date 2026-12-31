// SPDX-License-Identifier: GPL-3.0-only
#include <initguid.h>
#include "ui.h"
#include <cmath>
#include <cstdlib>
#include <sstream>
bool Ui::begin() {
  if (!d2) {
    if (FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, __uuidof(ID2D1Factory), nullptr,
                                 (void**)&d2)) ||
        FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
                                   (IUnknown**)&dw)))
      return false;
    auto p = D2D1::StrokeStyleProperties(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND,
                                         D2D1_CAP_STYLE_ROUND, D2D1_LINE_JOIN_ROUND);
    d2->CreateStrokeStyle(p, nullptr, 0, &round);
  }
  if (!rt) {
    RECT r;
    GetClientRect(wnd, &r);
    auto p = D2D1::RenderTargetProperties();
    p.dpiX = p.dpiY = 96;
    if (FAILED(d2->CreateHwndRenderTarget(
            p, D2D1::HwndRenderTargetProperties(wnd, D2D1::SizeU(r.right, r.bottom)), &rt)))
      return false;
    rt->CreateSolidColorBrush(D2D1::ColorF(1, 1, 1), &br);
  }
  rt->BeginDraw();
  rt->SetTransform(D2D1::Matrix3x2F::Scale(scale, scale));
  rt->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
  rt->Clear(D2D1::ColorF(Back.r, Back.g, Back.b));
  hits.clear();
  hot.clear();
  moving = false;
  return true;
}
void Ui::end() {
  if (rt->EndDraw() == (HRESULT)D2DERR_RECREATE_TARGET) lost();
}
void Ui::lost() {
  if (br) br->Release();
  if (rt) rt->Release();
  br = nullptr;
  rt = nullptr;
}
void Ui::size(int w, int h) {
  if (rt) rt->Resize(D2D1::SizeU(w, h));
}
ID2D1SolidColorBrush* Ui::ink(Col c) {
  br->SetColor(D2D1::ColorF(c.r, c.g, c.b, c.a));
  return br;
}
void Ui::box(float x, float y, float w, float h, float r, Col c) {
  if (w <= 0 || h <= 0) return;
  rt->FillRoundedRectangle(D2D1::RoundedRect(D2D1::RectF(x, y, x + w, y + h), r, r), ink(c));
}
void Ui::edge(float x, float y, float w, float h, float r, Col c, float t) {
  rt->DrawRoundedRectangle(
      D2D1::RoundedRect(D2D1::RectF(x + t / 2, y + t / 2, x + w - t / 2, y + h - t / 2), r, r),
      ink(c), t);
}
void Ui::line(float a, float b, float c, float d, float t, Col k) {
  rt->DrawLine(D2D1::Point2F(a, b), D2D1::Point2F(c, d), ink(k), t, round);
}
void Ui::moon(float x, float y, float r, float phase, Col lit, Col dark) {
  rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(x, y), r, r), ink(dark));
  if (phase > .97f) {
    rt->FillEllipse(D2D1::Ellipse(D2D1::Point2F(x, y), r, r), ink(lit));
    return;
  }
  ID2D1PathGeometry* g;
  if (FAILED(d2->CreatePathGeometry(&g))) return;
  ID2D1GeometrySink* s;
  g->Open(&s);
  const float q = .5523f;
  float e = (1 - 2 * phase) * r;
  s->BeginFigure(D2D1::Point2F(x, y - r), D2D1_FIGURE_BEGIN_FILLED);
  auto half = [&](float w, float up) {
    s->AddBezier(D2D1::BezierSegment(D2D1::Point2F(x + w * q, y - r * up),
                                     D2D1::Point2F(x + w, y - r * q * up),
                                     D2D1::Point2F(x + w, y)));
    s->AddBezier(D2D1::BezierSegment(D2D1::Point2F(x + w, y + r * q * up),
                                     D2D1::Point2F(x + w * q, y + r * up),
                                     D2D1::Point2F(x, y + r * up)));
  };
  half(r, 1);
  half(e, -1);
  s->EndFigure(D2D1_FIGURE_END_CLOSED);
  s->Close();
  s->Release();
  rt->FillGeometry(g, ink(lit));
  g->Release();
}
void Ui::icon(const char* n, float x, float y, float size, Col c) {
  static const std::map<string, const char*> all = {
      {"close", "l 6 6 18 18|l 18 6 6 18"},
      {"min", "l 5 12 19 12"},
      {"plus", "l 12 4.5 12 19.5|l 4.5 12 19.5 12"},
      {"play", "f 7 4 7 20 19.5 12"},
      {"down", "l 12 3.5 12 15|l 7 10.5 12 15.5|l 17 10.5 12 15.5|l 4.5 20 19.5 20"},
      {"folder", "l 3 6 3 19|l 3 19 21 19|l 21 19 21 8|l 21 8 12 8|l 12 8 10 5|l 10 5 3 5"},
      {"trash",
       "l 4 6.5 20 6.5|l 9.5 3.5 14.5 3.5|l 6 6.5 7 20.5|l 18 6.5 17 20.5|l 7 20.5 17 20.5"},
      {"shield",
       "l 12 2.8 20 6|l 4 6 12 2.8|l 4 6 4 11.5|l 20 6 20 11.5|l 4 11.5 12 21|l 20 11.5 12 21"},
      {"check", "l 4.5 12.5 9.8 17.8|l 9.8 17.8 19.5 7"}};
  auto i = all.find(n);
  if (i == all.end()) return;
  std::istringstream s(i->second);
  string part;
  float k = size / 24, t = 2.3f * k;
  auto P = [&](float a, float b) { return D2D1::Point2F(x + a * k, y + b * k); };
  while (std::getline(s, part, '|')) {
    std::istringstream q(part);
    char w;
    float a, b, d, e, f, g;
    q >> w >> a >> b >> d;
    if (w == 'o') {
      rt->DrawEllipse(D2D1::Ellipse(P(a, b), d * k, d * k), ink(c), t);
      continue;
    }
    q >> e;
    if (w == 'l') {
      rt->DrawLine(P(a, b), P(d, e), ink(c), t, round);
      continue;
    }
    q >> f >> g;
    ID2D1PathGeometry* p;
    if (FAILED(d2->CreatePathGeometry(&p))) return;
    ID2D1GeometrySink* z;
    p->Open(&z);
    z->BeginFigure(P(a, b), D2D1_FIGURE_BEGIN_FILLED);
    z->AddLine(P(d, e));
    z->AddLine(P(f, g));
    z->EndFigure(D2D1_FIGURE_END_CLOSED);
    z->Close();
    z->Release();
    rt->FillGeometry(p, ink(c));
    rt->DrawGeometry(p, ink(c), 1.6f * k, round);
    p->Release();
  }
}
IDWriteTextLayout* Ui::lay(const string& s, float w, float h, float size, Align a, int weight,
                           bool wrap) {
  string k = std::to_string((int)(size * 10)) + "," + std::to_string(weight);
  auto& f = fonts[k];
  if (!f) {
    dw->CreateTextFormat(L"Segoe UI", nullptr, (DWRITE_FONT_WEIGHT)weight, DWRITE_FONT_STYLE_NORMAL,
                         DWRITE_FONT_STRETCH_NORMAL, size, L"en-us", &f);
    if (!f) return nullptr;
  }
  wstring t = wide(s);
  IDWriteTextLayout* l;
  if (FAILED(dw->CreateTextLayout(t.c_str(), (UINT32)t.size(), f, w, h, &l))) return nullptr;
  l->SetTextAlignment(a == Left     ? DWRITE_TEXT_ALIGNMENT_LEADING
                      : a == Middle ? DWRITE_TEXT_ALIGNMENT_CENTER
                                    : DWRITE_TEXT_ALIGNMENT_TRAILING);
  l->SetWordWrapping(wrap ? DWRITE_WORD_WRAPPING_WRAP : DWRITE_WORD_WRAPPING_NO_WRAP);
  l->SetParagraphAlignment(wrap ? DWRITE_PARAGRAPH_ALIGNMENT_NEAR
                                : DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
  if (!wrap) {
    DWRITE_TRIMMING z{DWRITE_TRIMMING_GRANULARITY_CHARACTER, 0, 0};
    IDWriteInlineObject* dots = nullptr;
    if (SUCCEEDED(dw->CreateEllipsisTrimmingSign(f, &dots)) && dots) {
      l->SetTrimming(&z, dots);
      dots->Release();
    }
  }
  return l;
}
float Ui::text(const string& s, float x, float y, float w, float h, float size, Col c, Align a,
               int weight, bool wrap) {
  auto l = lay(s, w, h, size, a, weight, wrap);
  if (!l) return 0;
  DWRITE_TEXT_METRICS m{};
  l->GetMetrics(&m);
  rt->DrawTextLayout(D2D1::Point2F(x, y), l, ink(c));
  l->Release();
  return wrap ? m.height : m.width;
}
float Ui::measure(const string& s, float w, float size, int weight) {
  auto l = lay(s, w, 2000, size, Left, weight, true);
  if (!l) return 0;
  DWRITE_TEXT_METRICS m{};
  l->GetMetrics(&m);
  l->Release();
  return m.height;
}
float Ui::ease(const string& id, float to, float speed) {
  auto i = vals.find(id);
  if (i == vals.end()) {
    vals[id] = to;
    return to;
  }
  float& v = i->second;
  if (fabsf(v - to) < .004f)
    v = to;
  else {
    v += (to - v) * std::min(1.f, dt * speed);
    moving = true;
  }
  return v;
}
float Ui::area(const string& id, float x, float y, float w, float h, std::function<void()> act) {
  bool in = mx >= x && my >= y && mx < x + w && my < y + h;
  hits.push_back({id, x, y, w, h, act});
  if (in) hot = id;
  vals.insert({"a:" + id, 0.f});
  return ease("a:" + id, in ? 1.f : 0.f, 18);
}
void Ui::click() {
  for (size_t i = hits.size(); i-- > 0;) {
    auto h = hits[i];
    if (mx >= h.x && my >= h.y && mx < h.x + h.w && my < h.y + h.h) {
      if (h.id == pressed && h.act) h.act();
      return;
    }
  }
}
