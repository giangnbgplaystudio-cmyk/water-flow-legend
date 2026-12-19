using TigerForge;
using Spine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PopupItemBase : ShopItemBase
{
    [SerializeField] protected Text timeTxt = null;

    [SerializeField] protected Text SaleText;
    [SerializeField] protected bool IsLimitedOffer = false;


    public override void Init()
    {
        base.Init();
        if (IsLimitedOffer)
        {
            SaleText.text = Localization.Get("s_limited_offer");
        }
        else
        {
            SaleText.text = string.Format(Localization.Get("s_sale_off"), (pack != null ? pack.salePercent : 0f).ToString("0.##"));
        }
    }

    public virtual void Update()
    {
        
    }

    protected void reloadWhenEndPack()
    {
        if (EventManager.EventExists(EventName.RELOAD_SALE_SHOP))
        {
            EventManager.EmitEvent(EventName.RELOAD_SALE_SHOP);
        }
        if (EventManager.EventExists(EventName.RELOAD_SALE_HOME))
        {
            EventManager.EmitEvent(EventName.RELOAD_SALE_HOME);
        }
        if (EventManager.EventExists(EventName.RELOAD_SALE_POPUP))
        {
            EventManager.EmitEvent(EventName.RELOAD_SALE_POPUP);
        }
    }
}
