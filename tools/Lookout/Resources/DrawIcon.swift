import SwiftUI

// Draw all icon sizes from the same vector mark as the sidebar.
@main
struct DrawIcon {
    @MainActor
    static func main() throws {
        let folder = URL(filePath: CommandLine.arguments[1])
        let icon = ZStack {
            RoundedRectangle(cornerRadius: 97, style: .continuous)
                .fill(LinearGradient(colors: [Color(hex: 0x2FD4BB), Color(hex: 0x0C858C), Color(hex: 0x0C4557)],
                                     startPoint: .topLeading, endPoint: .bottomTrailing))
                .overlay(RoundedRectangle(cornerRadius: 97, style: .continuous).strokeBorder(.white.opacity(0.32), lineWidth: 3))
                .frame(width: 416, height: 416)
                .shadow(color: .black.opacity(0.28), radius: 9, y: 7)
            ZStack {
                Circle().fill(LinearGradient(colors: [Color(hex: 0xFF9A60), Ink.gold], startPoint: .top, endPoint: .bottom))
                Circle().fill(Color(hex: 0xFFF6BE)).frame(width: 83, height: 83)
                ForEach(0..<3) { i in
                    let paint: [Color] = [Color(hex: 0xFFF6D8), Ink.aqua, Ink.teal]
                    Capsule().fill(paint[i]).frame(width: 210, height: 108)
                        .rotationEffect(.degrees(i == 1 ? 10 : -6)).offset(y: CGFloat(65 + i * 13))
                }
            }
            .frame(width: 188, height: 188).clipShape(Circle())
            LifeRing().frame(width: 338, height: 338)
                .shadow(color: Color.black.opacity(0.27), radius: 8, y: 10)
        }
        .frame(width: 512, height: 512)
        for points in [16, 32, 128, 256, 512] {
            for scale in [1, 2] {
                let renderer = ImageRenderer(content: icon)
                renderer.scale = CGFloat(points * scale) / 512
                guard let image = renderer.cgImage,
                      let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:])
                else { throw CocoaError(.fileWriteUnknown) }
                let name = "icon_\(points)x\(points)" + (scale == 2 ? "@2x" : "") + ".png"
                try data.write(to: folder.appending(path: name))
            }
        }
    }
}
