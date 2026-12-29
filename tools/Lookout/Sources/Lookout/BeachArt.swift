import SwiftUI

extension Color {
    init(hex value: UInt32) {
        self.init(.sRGB, red: Double(value >> 16 & 255) / 255,
            green: Double(value >> 8 & 255) / 255, blue: Double(value & 255) / 255)
    }
}

enum Ink {
    static let navy = Color(hex: 0x103A46)
    static let rail = Color(hex: 0x103A44)
    static let slate = Color(hex: 0x506D74)
    static let faint = Color(hex: 0x698186)
    static let teal = Color(hex: 0x08796F)
    static let aqua = Color(hex: 0x38C7B7)
    static let mint = Color(hex: 0xE3F6F1)
    static let page = Color(hex: 0xF5F8F6)
    static let line = Color(hex: 0xDCE7E4)
    static let coral = Color(hex: 0xF36B4C)
    static let red = Color(hex: 0xBE4536)
    static let gold = Color(hex: 0xFFC453)
    static let sand = Color(hex: 0xFFF1D8)
}

// A vector postcard. Anchor the tower to the right so the title has space at any window size.
struct Shoreline: View {
    var body: some View {
        Canvas { canvas, size in
            let scale = size.height / 188
            let w = size.width / scale
            canvas.scaleBy(x: scale, y: scale)
            let art = Illustration(g: canvas)
            art.sky(w)
            art.ocean(w)
            art.foreground(w)
        }
        .accessibilityHidden(true)
        .allowsHitTesting(false)
    }
}

private struct Illustration {
    var g: GraphicsContext

    func rect(_ color: UInt32, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ radius: CGFloat = 0) {
        g.fill(Path(roundedRect: CGRect(x: x, y: y, width: w, height: h), cornerRadius: radius),
            with: .color(Color(hex: color)))
    }

    func polygon(_ color: UInt32, _ points: [(CGFloat, CGFloat)]) {
        var p = Path()
        for (i, xy) in points.enumerated() {
            let point = CGPoint(x: xy.0, y: xy.1)
            if i == 0 { p.move(to: point) } else { p.addLine(to: point) }
        }
        p.closeSubpath()
        g.fill(p, with: .color(Color(hex: color)))
    }

    func stroke(_ color: UInt32, _ x: CGFloat, _ y: CGFloat, _ u: CGFloat, _ v: CGFloat, _ width: CGFloat = 2) {
        var path = Path()
        path.move(to: CGPoint(x: x, y: y))
        path.addLine(to: CGPoint(x: u, y: v))
        g.stroke(path, with: .color(Color(hex: color)), style: StrokeStyle(lineWidth: width, lineCap: .round))
    }

    func sky(_ w: CGFloat) {
        let bounds = CGRect(x: 0, y: 0, width: w, height: 188)
        g.fill(Path(bounds), with: .linearGradient(Gradient(colors: [
            Color(hex: 0xFFECD2), Color(hex: 0xFFDEAD), Color(hex: 0xFFAF81)
        ]), startPoint: .init(x: w * 0.25, y: 130), endPoint: .init(x: w * 0.9, y: -25)))
        let x = w - 305
        for (r, alpha) in [(90.0, 0.12), (68.0, 0.23), (49.0, 1)] {
            g.fill(Path(ellipseIn: CGRect(x: x - r, y: 80 - r, width: 2*r, height: 2*r)),
                with: .color(Color(hex: 0xFFF7B7).opacity(alpha)))
        }
        rect(0xFFE1AB, x - 49, 92, 96, 3)
        rect(0xFFD7A4, x - 48, 100, 96, 4)
        rect(0xFFD7A4, x - 46, 108, 90, 5)
        cloud(w - 487, 47, 0.74)
        cloud(w - 272, 60, 0.65)
        cloud(w - 145, 27, 0.88)
        cloud(w - 592, 96, 0.48)
        gull(w - 387, 34, 1.05)
        gull(w - 417, 49, 0.68)
        gull(w - 365, 53, 0.60)
        gull(w - 248, 31, 0.60)
    }

    func cloud(_ x: CGFloat, _ y: CGFloat, _ s: CGFloat) {
        var cloud = g
        cloud.opacity = 0.58
        cloud.translateBy(x: x, y: y)
        cloud.scaleBy(x: s, y: s)
        var path = Path()
        path.move(to: .init(x: -50, y: 0))
        path.addQuadCurve(to: .init(x: -23, y: -8), control: .init(x: -44, y: -13))
        path.addCurve(to: .init(x: 10, y: -12), control1: .init(x: -18, y: -30), control2: .init(x: 5, y: -30))
        path.addQuadCurve(to: .init(x: 32, y: -5), control: .init(x: 28, y: -18))
        path.addLine(to: .init(x: 58, y: 0))
        path.closeSubpath()
        cloud.fill(path, with: .color(Color(hex: 0xFFF9E3)))
        cloud.fill(Path(roundedRect: .init(x: -63, y: 4, width: 49, height: 3), cornerRadius: 2), with: .color(.white))
    }

    func gull(_ x: CGFloat, _ y: CGFloat, _ s: CGFloat) {
        var path = Path()
        path.move(to: .init(x: -11, y: -4))
        path.addQuadCurve(to: .init(x: 0, y: 0), control: .init(x: -4, y: -5))
        path.addQuadCurve(to: .init(x: 11, y: -6), control: .init(x: 4, y: -7))
        var bird = g
        bird.translateBy(x: x, y: y)
        bird.scaleBy(x: s, y: s)
        bird.stroke(path, with: .color(Ink.navy), style: .init(lineWidth: 2.4, lineCap: .round))
    }

    func ocean(_ w: CGFloat) {
        // Far islands, a striped sail, and the reflection beneath the sun.
        polygon(0xF5B380, [(w-234,116),(w-188,92),(w-119,83),(w-89,70),(w,57),(w,128)])
        polygon(0x6FABA4, [(w-222,118),(w-144,98),(w-83,96),(w-55,83),(w,80),(w,125)])
        let horizon = CGRect(x: 0, y: 116, width: w, height: 72)
        g.fill(Path(horizon), with: .linearGradient(Gradient(colors: [Color(hex: 0x58BDB3), Color(hex: 0x1C9995)]),
            startPoint: .init(x: 0, y: 116), endPoint: .init(x: 0, y: 184)))
        rect(0xFFEAD1, 0, 115, w, 1)
        for (d, y, width) in [(-29.0, 117.0, 60.0),(-36, 121, 39),(8, 121, 31),(-18, 125, 49),(-33,129,44),(-20,133,31)] {
            rect(0xFFF2BC, w - 305 + d, y, width, 2, 1)
        }
        var boat = self
        boat.g.translateBy(x: w - 444, y: 119)
        boat.stroke(0x235560, 0, -38, 0, 0, 1.6)
        boat.polygon(0xFFFEED, [(-2,-36),(-2,-3),(-24,-3)])
        boat.polygon(0xE96E4B, [(2,-28),(2,-4),(17,-4)])
        boat.polygon(0x22636A, [(-23,0),(20,0),(13,6),(-17,6)])
        boat.rect(0xFFCB65, -15, 7, 28, 1.5, 1)
        for i in 0..<30 {
            let x = w - CGFloat((i * 89 + 65) % 966)
            let y = 121 + CGFloat((i * 7) % 33)
            rect(i % 3 == 0 ? 0xB1E7D5 : 0x81D5C7, x, y, CGFloat(8 + i * 11 % 37), 1.8, 1)
        }
        // Soft mist behind the large type.
        g.fill(Path(horizon), with: .linearGradient(Gradient(colors: [
            Color(hex: 0xFFECD2), Color(hex: 0xFFECD2).opacity(0.90), Color(hex: 0xFFDEB3).opacity(0)
        ]), startPoint: .init(x: 0, y: 0), endPoint: .init(x: w * 0.5, y: 0)))
    }

    func foreground(_ w: CGFloat) {
        for (offset, color) in [(-10.0, 0x87D4C4 as UInt32),(-5,0xE0F6DB),(0,0xFFE3A9)] {
            var shore = Path()
            shore.move(to: .init(x: -3, y: 159 + offset))
            shore.addCurve(to: .init(x: w - 335, y: 162 + offset),
                control1: .init(x: w * 0.26, y: 142 + offset), control2: .init(x: w - 517, y: 200 + offset))
            shore.addCurve(to: .init(x: w + 1, y: 133 + offset),
                control1: .init(x: w - 246, y: 138 + offset), control2: .init(x: w - 108, y: 155 + offset))
            shore.addLine(to: .init(x: w+1,y: 204))
            shore.addLine(to: .init(x: -3,y: 204))
            shore.closeSubpath()
            g.fill(shore, with: .color(Color(hex: color)))
        }
        polygon(0xFFCC85, [(w-341,188),(w-221,176),(w-158,179),(w,130),(w,188)])
        for i in 0..<18 {
            let x = w - CGFloat(i * 71 % 283)
            rect(0xECAF6F, x, 162 + CGFloat((i * 5) % 22), CGFloat(2 + i % 7), 2, 1)
        }
        var tower = self
        tower.g.translateBy(x: w - 220, y: 47)
        tower.lifeguard()
        var palm = self
        palm.g.translateBy(x: w - 34, y: 165)
        palm.palmTree()
        palm.g.translateBy(x: -55, y: -12)
        palm.g.scaleBy(x: -0.57, y: 0.57)
        palm.palmTree()
    }

    func lifeguard() {
        let dark: UInt32 = 0x204653
        let red: UInt32 = 0xEF5942
        let white: UInt32 = 0xFFFBE8
        polygon(0xEAAB70, [(-30,118),(47,109),(112,111),(61,119)])
        stroke(dark, 13, 72, 9, 114, 5)
        stroke(dark, 69, 75, 72, 112, 5)
        stroke(dark, 49, 75, 51, 114, 5)
        stroke(dark, 12, 82, 51, 110, 3)
        stroke(dark, 51, 81, 11, 110, 3)
        stroke(dark, 72, 79, 50, 107, 3)
        for i in 0..<6 {
            let n = CGFloat(i)
            stroke(0xE39455, -30 + n * 6, 113 - n * 6, -12 + n * 6, 113 - n * 6, 3)
        }
        stroke(dark, -32, 118, 7, 77, 3.5)
        stroke(dark, -14, 118, 24, 77, 3.5)
        stroke(dark, -31, 104, 8, 63, 2.5)
        stroke(dark, -31, 104, -31, 118, 2.5)
        stroke(dark, 63, 22, 63, -31, 2)
        polygon(red, [(63,-31),(94,-24),(63,-16)])
        polygon(0xBD423C, [(47,19),(72,19),(72,76),(47,76)])
        rect(white, 4, 22, 46, 54)
        rect(red, 4, 48, 47, 27)
        rect(dark, 7, 28, 40, 17)
        rect(0x397484, 9, 30, 35, 12)
        polygon(0x669BA0, [(18,30),(27,30),(17,42),(9,42)])
        rect(white, 26, 27, 2.5, 19)
        rect(dark, 54, 28, 15, 18)
        polygon(dark, [(-5,22),(20,6),(51,6),(81,22)])
        polygon(red, [(-6,21),(23,4),(54,4),(83,21)])
        polygon(0xD2463C, [(24,5),(54,5),(83,21),(49,21)])
        stroke(white, -5, 22, 82, 22, 3.5)
        rect(white, 24, 51, 6, 16)
        rect(white, 19, 56, 16, 6)
        rect(dark, -7, 75, 91, 5, 1)
        for i in 0..<5 { rect(white, -5 + CGFloat(i) * 22, 63, 2.5, 13) }
        rect(white, -6, 62, 90, 2.6)
        // A waxed longboard leaning against the deck.
        var board = self
        board.g.translateBy(x: 83, y: 87)
        board.g.rotate(by: .degrees(14))
        board.rect(white, -6.5, -29, 13, 58, 6.4)
        board.rect(0xFFAC35, -5, -28, 10, 56, 5)
        board.rect(white, -5, -12, 10, 7)
        board.rect(0xE7543D, -5, -4, 10, 4)
        board.rect(white, -0.75, -27, 1.5, 55)
    }

    func palmTree() {
        var trunk = Path()
        trunk.move(to: .init(x: -8, y: 0))
        trunk.addQuadCurve(to: .init(x: -24, y: -117), control: .init(x: -9, y: -78))
        trunk.addLine(to: .init(x: -19,y: -118))
        trunk.addQuadCurve(to: .init(x: 6,y: 0), control: .init(x: -2,y: -74))
        trunk.closeSubpath()
        g.fill(trunk, with: .color(Color(hex: 0x704C43)))
        for (angle, length, color) in [
            (149.0, 70.0, 0x12665B as UInt32), (177, 88, 0x238572), (212, 74, 0x167969),
            (245, 63, 0x186957), (301, 71, 0x238572), (340, 89, 0x0D7363),
            (10, 64, 0x115C52), (45, 64, 0x0E584D), (115, 53, 0x155449)
        ] {
            var leaf = g
            leaf.translateBy(x: -22, y: -115)
            leaf.rotate(by: .degrees(angle))
            leaf.scaleBy(x: length / 75, y: angle > 100 && angle < 270 ? -1 : 1)
            var path = Path()
            path.move(to: .zero)
            path.addQuadCurve(to: .init(x:75,y:15), control:.init(x:36,y:-46))
            for point in [(53.0,4.0),(48,-4),(49,3),(35,-1),(30,-10),(30,-2),(18,-2),(13,-7),(14,-2),(0,0)] {
                path.addLine(to: .init(x:point.0, y:point.1))
            }
            leaf.fill(path, with: .color(Color(hex: color)))
        }
    }
}

struct LifeRing: View {
    var body: some View {
        GeometryReader { geo in
            let d = min(geo.size.width, geo.size.height)
            ZStack {
                Circle().stroke(Color(hex: 0xFFFAE9), lineWidth: d * 0.229)
                ForEach(0..<4) { i in
                    Circle().trim(from: 0, to: 0.13).stroke(
                        LinearGradient(colors: [Color(hex: 0xFF9466), Color(hex: 0xF4523D)],
                            startPoint: .top, endPoint: .bottom), lineWidth: d * 0.234)
                        .rotationEffect(.degrees(90 * Double(i) + 1))
                }
                Circle().stroke(.white.opacity(0.45), lineWidth: d * 0.025).padding(-d * 0.075)
            }
            .padding(d * 0.12)
            .frame(width: d, height: d)
        }
        .aspectRatio(1, contentMode: .fit)
        .accessibilityHidden(true)
    }
}
