import SwiftUI

extension Font {
    static func round(_ size: CGFloat, _ weight: Weight = .regular) -> Font {
        .system(size: size, weight: weight, design: .rounded)
    }
    static func mono(_ size: CGFloat = 12, _ weight: Weight = .medium) -> Font {
        .system(size: size, weight: weight, design: .monospaced)
    }
}

enum Tone { case primary, secondary, plain, danger, sunny }

struct CoastButton: ButtonStyle {
    var tone: Tone = .secondary
    var compact = false
    @Environment(\.isEnabled) private var enabled

    func makeBody(configuration: Configuration) -> some View {
        LabelView(content: configuration.label, tone: tone, compact: compact,
             pressed: configuration.isPressed, enabled: enabled)
    }

    private struct LabelView: View {
        let content: ButtonStyleConfiguration.Label
        let tone: Tone
        let compact: Bool
        let pressed: Bool
        let enabled: Bool
        @State private var hovering = false

        private var fill: Color {
            switch tone {
            case .primary: Ink.teal
            case .sunny: Ink.coral
            case .secondary: .white
            case .plain: .clear
            case .danger: Color(hex: 0xFDECE7)
            }
        }
        private var ink: Color {
            switch tone {
            case .primary: .white
            case .sunny: Color(hex: 0x3B211B)
            case .secondary: Ink.navy
            case .plain: Ink.teal
            case .danger: Ink.red
            }
        }

        var body: some View {
            content
                .font(.round(compact ? 12 : 13, .bold))
                .foregroundStyle(ink)
                .padding(.horizontal, compact ? 10 : 14)
                .frame(height: compact ? 30 : 37)
                .background(fill, in: RoundedRectangle(cornerRadius: compact ? 9 : 11))
                .overlay {
                    RoundedRectangle(cornerRadius: compact ? 9 : 11)
                        .fill(Ink.navy.opacity(pressed ? 0.14 : hovering && enabled ? 0.06 : 0))
                        .strokeBorder(tone == .secondary ? Ink.line : .clear, lineWidth: 1)
                }
                .contentShape(Rectangle())
                .opacity(enabled ? 1 : 0.48)
                .scaleEffect(pressed ? 0.98 : 1)
                .animation(.easeOut(duration: 0.12), value: pressed)
                .onHover { hovering = $0 }
        }
    }
}

extension ButtonStyle where Self == CoastButton {
    static func coast(_ tone: Tone = .secondary, compact: Bool = false) -> CoastButton {
        CoastButton(tone: tone, compact: compact)
    }
}

struct Tag: View {
    let title: String
    var color = Ink.teal
    var fill = Ink.mint

    init(_ title: String, _ color: Color = Ink.teal, _ fill: Color = Ink.mint) {
        self.title = title
        self.color = color
        self.fill = fill
    }

    var body: some View {
        Text(title).font(.round(11, .bold)).foregroundStyle(color)
            .lineLimit(1).fixedSize().padding(.horizontal, 8).padding(.vertical, 4)
            .background(fill, in: Capsule())
    }
}

struct Overline: View {
    let title: String
    var color: Color
    init(_ title: String, color: Color = Ink.slate) { self.title = title; self.color = color }
    var body: some View {
        Text(title.uppercased()).font(.round(10, .heavy)).tracking(1.45).foregroundStyle(color)
    }
}

struct Card<Content: View>: View {
    var inset: CGFloat = 20
    @ViewBuilder var content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 14) { content }
            .padding(inset)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(.white, in: RoundedRectangle(cornerRadius: 18))
            .overlay(RoundedRectangle(cornerRadius: 18).strokeBorder(Ink.line))
            .shadow(color: Ink.navy.opacity(0.03), radius: 4, y: 2)
    }
}

struct SectionTitle: View {
    let text: String
    let count: Int?
    var symbol: String?
    init(_ text: String, _ count: Int? = nil, symbol: String? = nil) {
        self.text = text
        self.count = count
        self.symbol = symbol
    }
    var body: some View {
        HStack(spacing: 8) {
            if let symbol { Image(systemName: symbol).foregroundStyle(Ink.teal) }
            Text(text).font(.round(17, .bold)).foregroundStyle(Ink.navy)
            if let count { Tag("\(count)", Ink.slate, Color(hex: 0xE4EDEB)) }
        }
    }
}

struct CopyButton: View {
    @Environment(LookoutModel.self) var model
    let value: String
    var label = "Copy"
    @State private var copied = false
    var body: some View {
        Button {
            model.copy(value, "\(label.replacingOccurrences(of: "Copy ", with: "").capitalized) copied")
            copied = true
            Task {
                try? await Task.sleep(for: .seconds(1.5))
                copied = false
            }
        } label: {
            Image(systemName: copied ? "checkmark" : "doc.on.doc")
                .font(.system(size: 12, weight: .semibold))
                .frame(width: 24, height: 24).contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(label)
        .accessibilityLabel(label)
    }
}

struct InfoLine: View {
    let label: String
    let value: String
    var copy = false
    var body: some View {
        HStack(spacing: 6) {
            Text(label).foregroundStyle(Ink.slate)
            Spacer(minLength: 6)
            Text(copy && value.count > 25 ? "\(value.prefix(8))…\(value.suffix(4))" : value)
                .font(copy ? .mono() : .round(13, .semibold)).foregroundStyle(Ink.navy)
                .lineLimit(1).help(value)
            if copy { CopyButton(value: value, label: "Copy \(label)").foregroundStyle(Ink.teal) }
        }
        .font(.round(13, .medium))
        .frame(minHeight: 21)
    }
}

struct Island: View {
    let icon: String
    let title: String
    let hint: String
    var body: some View {
        VStack(spacing: 8) {
            Image(systemName: icon).font(.system(size: 23, weight: .medium)).foregroundStyle(Ink.teal)
            Text(title).font(.round(16, .bold)).foregroundStyle(Ink.navy)
            Text(hint).font(.round(13)).foregroundStyle(Ink.slate)
                .multilineTextAlignment(.center).frame(maxWidth: 380)
        }
        .padding(26)
        .frame(maxWidth: .infinity)
        .background(Ink.mint.opacity(0.64), in: RoundedRectangle(cornerRadius: 16))
    }
}

struct NoticeView: View {
    let notice: Notice
    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: notice.error ? "exclamationmark.circle.fill" : notice.symbol)
                .foregroundStyle(notice.error ? Ink.gold : Ink.aqua)
            Text(notice.text).font(.round(13, .semibold)).foregroundStyle(.white)
        }
        .padding(.horizontal, 18).padding(.vertical, 12)
        .background(Ink.navy, in: RoundedRectangle(cornerRadius: 15))
        .shadow(color: Ink.navy.opacity(0.16), radius: 12, y: 4)
        .allowsHitTesting(false)
    }
}

struct Avatar: View {
    let member: Member
    var size: CGFloat = 40
    private static let colors: [UInt32] = [0x167C74, 0x7E5FAA, 0xB54A37, 0x31658D, 0xB35A12, 0x436A51]
    private static let symbols = ["sailboat.fill", "fish.fill", "sun.max.fill", "water.waves", "beach.umbrella.fill", "leaf.fill"]

    var body: some View {
        let i = max(0, member.number - 1) % Self.colors.count
        let color = Color(hex: Self.colors[i])
        Image(systemName: Self.symbols[i]).font(.system(size: size * 0.44, weight: .semibold))
            .foregroundStyle(color)
            .frame(width: size, height: size)
            .background(color.opacity(0.12), in: Circle())
            .accessibilityHidden(true)
    }
}
