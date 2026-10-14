using Periphery.Core.Headset;

namespace Periphery.Core.Tests;

public class McHoseHeadsetSkinsTests
{
    // Trimmed from MCHOSE HUB's files/config/mc_main_store_key.json.
    static string Store(int checkIndex) => $$"""
        {"webIndexListLen":1,"webIndexList":[{"productName":"MCHOSE V9 PRO","colorList":[
          {"color":"color-white","pic":"https://cdn.mchose.com.cn/configCenter/assets/img/headset/V9Pro_whiteSilver.png"},
          {"color":"color-red-black","pic":"https://cdn.mchose.com.cn/configCenter/assets/img/headset/V9Pro_blackRed.png"},
          {"color":"color-from-the-future","pic":"https://cdn.mchose.com.cn/x.png"}],
          "checkIndex":{{checkIndex}},"lockIndex":1}]}
        """;

    [Fact]
    public void Picks_the_checked_colour_for_the_product()
    {
        Assert.Equal("Black Red", McHoseHeadsetSkins.Resolve(Store(1), "MCHOSE V9 PRO")?.Name);
        Assert.Equal("v9pro-white-silver", McHoseHeadsetSkins.Resolve(Store(0), "mchose v9 pro")?.Image);
    }

    [Fact]
    public void Out_of_range_index_falls_back_to_the_first_colour()
    {
        Assert.Equal("White Silver", McHoseHeadsetSkins.Resolve(Store(9), "MCHOSE V9 PRO")?.Name);
    }

    [Fact]
    public void Unknown_products_and_colours_have_no_skin()
    {
        Assert.Null(McHoseHeadsetSkins.Resolve(Store(0), "MCHOSE G9 PRO"));
        Assert.Null(McHoseHeadsetSkins.Resolve(Store(2), "MCHOSE V9 PRO"));
        Assert.Null(McHoseHeadsetSkins.Resolve("{}", "MCHOSE V9 PRO"));
    }
}
