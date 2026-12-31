// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include "core.h"
#include <d2d1.h>
#include <dwrite.h>
#include <map>
struct Col {
  float r, g, b, a = 1;
};
inline Col hex(unsigned h, float a = 1) {
  return {(h >> 16 & 255) / 255.f, (h >> 8 & 255) / 255.f, (h & 255) / 255.f, a};
}
inline Col mix(Col a, Col b, float k) {
  return {a.r + (b.r - a.r) * k, a.g + (b.g - a.g) * k, a.b + (b.b - a.b) * k,
          a.a + (b.a - a.a) * k};
}
const Col Back = hex(0x09090b), Bar = hex(0x131316), Card = hex(0x17171a), Over = hex(0x2a2a2f),
          Rule = hex(0x26262b), Edge = hex(0x34343a), Dim = hex(0x8f8f98), White = hex(0xf4f4f5),
          Red = hex(0xff9b9b);
enum Align { Left, Middle, Right };
struct Ui {
  HWND wnd = nullptr;
  float scale = 1, mx = -1, my = -1;
  bool down = false, moving = false;
  string hot, pressed;
  float dt = .016f;
  bool begin();
  void end();
  void lost();
  void size(int w, int h);
  void box(float x, float y, float w, float h, float r, Col c);
  void edge(float x, float y, float w, float h, float r, Col c, float t = 1.5f);
  void line(float x1, float y1, float x2, float y2, float t, Col c);
  void moon(float x, float y, float r, float phase, Col lit, Col dark);
  void icon(const char* name, float x, float y, float size, Col c);
  float text(const string& s, float x, float y, float w, float h, float size, Col c, Align a = Left,
             int weight = 400, bool wrap = false);
  float measure(const string& s, float w, float size, int weight);
  float area(const string& id, float x, float y, float w, float h, std::function<void()> act);
  float ease(const string& id, float to, float speed = 14);
  void click();

 private:
  struct Hit {
    string id;
    float x, y, w, h;
    std::function<void()> act;
  };
  std::vector<Hit> hits;
  std::map<string, float> vals;
  ID2D1Factory* d2 = nullptr;
  IDWriteFactory* dw = nullptr;
  ID2D1HwndRenderTarget* rt = nullptr;
  ID2D1SolidColorBrush* br = nullptr;
  ID2D1StrokeStyle* round = nullptr;
  std::map<string, IDWriteTextFormat*> fonts;
  IDWriteTextLayout* lay(const string& s, float w, float h, float size, Align a, int weight,
                         bool wrap);
  ID2D1SolidColorBrush* ink(Col c);
};
